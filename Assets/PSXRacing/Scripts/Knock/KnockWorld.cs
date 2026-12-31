using System.Collections.Concurrent;
using System.Collections.Generic;
using PSXRacing.City;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PSXRacing
{
    /// <summary>
    /// SIGNS AND MAILBOXES GIVE WAY (knock-1226, the LAB row "knockover"). Owner 12-26: "objects like street signs, stop signs, mailboxes
    /// should be able to hit and drive through/over. Need for Speed Underground/Carbon did a good job of this. It slowed you down (and
    /// cause minor damage to the car) and the object would go slide across the road."
    ///
    /// What stands: the city's STOP signs and small road signs (drawn into a tile's one mesh, no collider: a car drove through them like
    /// through air), its mailboxes and litter bins (the kit's lists), a mountain stage's side-road signs. Where each stands is read off
    /// the tile's arrays on the thread that reads the tile, and kept in 8 m cells.
    ///
    /// The hit: every physics step each car asks its own cells whether its box, carried on by one step, meets a foot. No collider and no
    /// contact is involved, so nothing here can stop a car dead, throw it or turn it over, and there is no "which of the two" to get
    /// wrong. The piece's triangles are blanked in the live mesh and the same piece stands up loose (KnockCut), struck at bumper height
    /// (KnockPiece). The car pays once: some speed, a small tug, a jolt, a scuff, now and then a lamp.
    ///
    /// What was knocked stays down for the drive, also when its tile goes and comes back; a load brings everything back, and so does
    /// the start of a replay (its cars knock them again). OFF: nothing of this runs.
    /// </summary>
    [DefaultExecutionOrder(-40)]
    public sealed class KnockWorld : MonoBehaviour
    {
        // ------------------------------------------------------------------ the row
        static bool on = System.Environment.GetEnvironmentVariable("PSX_KNOCKOVER") != "0";
        public static bool On
        {
            get => on;
            set
            {
                if (on == value) return;
                on = value;
                if (!Application.isPlaying) return;
                if (on) { Wake(); me.GatherScene(); me.GatherLive(); }
                else if (me != null) { me.RestoreAll(); var keep = me.copies.ToArray(); me.copies.Clear(); me.Clear(); me.copies.AddRange(keep); }   // (the scene still draws its copy)
            }
        }
        /// <summary>No more than this many on the move at once; no more than this many lying about.</summary>
        public const int MostMoving = 40, MostLying = 240;
        /// <summary>Slower than this (5 mph) a thing is pushed over, not struck off.</summary>
        public const float GentleMps = 2.2f;
        const float Cell = 8f, HideM = 320f;

        static KnockWorld me;
        public static KnockWorld Instance => me;
        /// <summary>For the tests: the car, the thing, its speed before (m/s), what it lost (m/s).</summary>
        public static event System.Action<KnockCar, KnockThing, KnockPiece, float, float> Knocked;
        /// <summary>The last step's cost, ms, and the counts (the probe).</summary>
        public static double StepMs, WorstStepMs, WorstHitMs, LastHitMs;
        /// <summary>For the tests: what the dearest step and the dearest hit were made of, and how many steps cost how much (under 0.05, 0.1, 0.2, 0.5, 1, 2, 5 ms, more).</summary>
        public static string WorstStepWhat = "", WorstHitWhat = "";
        public static readonly int[] StepsOf = new int[8];
        /// <summary>For the tests: a clock that runs only while this thread runs (ms). Null: the wall's.</summary>
        public static System.Func<double> Clock;
        public static double Now => Clock != null ? Clock() : System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        /// <summary>For the tests: the last hit's parts, ms: the loose piece, push and damage, sound, camera and pad.</summary>
        public static readonly double[] HitParts = new double[5];
        static double testMs;
        public static double WorstWallMs; public static string WorstWallWhat = "";
        public static void ResetCosts() { WorstWallMs = 0.0; WorstWallWhat = ""; WorstStepMs = WorstHitMs = 0.0; WorstStepWhat = WorstHitWhat = ""; System.Array.Clear(StepsOf, 0, StepsOf.Length); }
        public int Standing { get; private set; }
        public int Down => gone.Count;
        public int Moving => moving.Count;
        public int Lying => lying.Count;
        public int Unreadable { get; private set; }

        // ------------------------------------------------------------------ what stands
        readonly Dictionary<long, List<KnockThing>> cells = new Dictionary<long, List<KnockThing>>();
        sealed class TileSet { public GameObject go; public readonly List<KnockThing> signs = new List<KnockThing>(), kit = new List<KnockThing>(); }
        readonly Dictionary<long, TileSet> tiles = new Dictionary<long, TileSet>();
        readonly List<long> order = new List<long>(), keys = new List<long>();
        readonly List<KnockThing> stage = new List<KnockThing>();
        const string Mine = " (knock)"; readonly List<Mesh> copies = new List<Mesh>();
        readonly Queue<long> toRead = new Queue<long>();
        /// <summary>The feet of what lies on the ground this drive (and which kind stood there).</summary>
        readonly HashSet<(int, int, byte)> gone = new HashSet<(int, int, byte)>();
        int sweep;

        /// <summary>From the threads that read tiles: the signs of a tile that is about to stand up.</summary>
        sealed class Read { public readonly List<KnockFind.Found> stops = new List<KnockFind.Found>(), signs = new List<KnockFind.Found>(); }
        static readonly ConcurrentDictionary<long, Read> read = new ConcurrentDictionary<long, Read>();

        // ------------------------------------------------------------------ what moves, what lies
        readonly List<KnockPiece> moving = new List<KnockPiece>(), lying = new List<KnockPiece>();
        readonly List<KnockCar> cars = new List<KnockCar>(), all = new List<KnockCar>(), spare = new List<KnockCar>();
        KnockSound sound;
        float nextCars, nextLie; readonly List<KnockPiece> nearLie = new List<KnockPiece>();
        bool replaying; float replayWas;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot()
        {
            CityTileCache.Edit -= OnRead; CityTileCache.Edit += OnRead;
            CityWorld.TreeFrameReady -= OnSigns; CityWorld.TreeFrameReady += OnSigns;
            CityWorld.TileBuilt -= OnTile; CityWorld.TileBuilt += OnTile;
            SceneManager.sceneLoaded -= OnScene; SceneManager.sceneLoaded += OnScene;
            me = null; read.Clear(); signShells.Clear(); kitShells.Clear();
        }

        static void Wake()
        {
            if (me != null) return;
            var g = new GameObject("KnockWorld");
            DontDestroyOnLoad(g);
            me = g.AddComponent<KnockWorld>();
            me.Sound(); me.Warm();
        }

        /// <summary>The first sign of a drive must cost what the tenth does: everything a hit runs is run once now, on a scrap of mesh, while the place loads.</summary>
        void Warm()
        {
            var m = new Mesh { name = "KnockWarm", vertices = new Vector3[4], normals = new Vector3[4], uv = new Vector2[4], colors32 = new Color32[4], triangles = new[] { 0, 1, 2, 2, 1, 3 } };
            var g = new GameObject("KnockWarm"); g.transform.SetParent(transform, false); g.transform.position = new Vector3(0f, -4000f, 0f);
            var t = new KnockThing { kind = KnockKind.StopSign, mesh = m, root = g.transform, tileGo = g, mats = new Material[] { null }, foot = g.transform.position, height = 2f, runs = new[] { new KnockRun { start = 0, count = 6, sub = 0 } } };
            // a car that is only a body, 4 km under the ground, drives into a sign that is only four points: the whole way of a real hit
            var b = g.AddComponent<Rigidbody>(); b.useGravity = false; b.mass = 1300f;
            var k = new KnockCar { rb = b, tr = g.transform, half = new Vector3(0.9f, 0.6f, 2.2f), rot = Quaternion.identity, pos = t.foot + new Vector3(0.3f, 0.6f, -2.3f), vel = new Vector3(0f, 0f, 12f) };
            var ears = Knocked; Knocked = null; Sound().Dumb(true);
            Add(t); Meet(k, 0.02f); all.Add(k); Step(0.02f); all.Clear();
            for (int i = moving.Count - 1; i >= 0; i--) if (moving[i].thing == t) { moving[i].Rehearse(k); moving[i].Show(0.5f); Drop(moving[i]); moving.RemoveAt(i); }
            if (!t.down) Off(t); else { KnockCut.Show(t); gone.Remove(Name(t)); }
            // (a big mesh counts its corners in 32 bits: the other half of the same code)
            m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32; m.triangles = new[] { 0, 1, 2, 2, 1, 3 }; t.kept = null;
            var s = Shell(false); verts.Clear(); mats.Clear(); KnockCut.Copy(t, Vector3.zero, verts, mats, s.mesh); KnockCut.Hide(t); KnockCut.Show(t); signShells.Push(s);
            // ...and the entry in the book of damage, in a book of nobody's
            for (int i = 0; i < 2; i++)
            {
                var nobody = DamageLedger.ForRehearsal(b, k.half); nobody.LookOnly = i == 1;
                for (int j = 0; j < 2; j++) nobody.Knock(DamageModel.ZFront, 1 - 2 * j, true, 0f, "SignPost", new Vector3(0.5f - j, -0.1f, 2.2f), Vector3.back, 0.02f);
            }
            Knocked = ears; Sound().Dumb(false); ResetCosts();
            Destroy(g); Destroy(m);
            KnockCut.WorstHideMs = KnockCut.WorstCopyMs = 0.0;
        }

        /// <summary>The same for the city's kit (mailboxes, bins), when the first tile that has one stands up.</summary>
        void WarmKit(byte kind)
        {
            if (kitWarm || !CityPropKit.KnockMesh(kind, out _, out _)) return;
            kitWarm = true;
            var g = new GameObject("KnockWarm"); g.transform.SetParent(transform, false); Vector3 at = new Vector3(0f, -4000f, 0f);
            var t = new KnockThing { kind = KnockKind.Mailbox, kitKind = kind, tileGo = g, at = Matrix4x4.Translate(at), foot = at, height = 1f };
            var p = Loose(t, KnockSpec.Of(t.kind));
            if (p != null) { p.Strike(Vector3.forward, 1f, p.p + Vector3.down); p.Step(0.02f, none); p.Show(0.5f); Drop(p); }
            Destroy(g);
        }
        bool kitWarm, camWarm;

        static void OnScene(Scene s, LoadSceneMode mode)
        {
            if (!on) return;
            Wake();
            if (mode == LoadSceneMode.Single) me.Clear();
            else if (me.stage.Count > 0) return;   // (something laid over the place: what is down stays down)
            me.GatherScene();
        }

        /// <summary>Everything forgotten (the scene it belonged to is gone).</summary>
        void Clear()
        {
            foreach (var p in moving) Drop(p);
            foreach (var p in lying) Drop(p);
            moving.Clear(); lying.Clear(); cells.Clear(); tiles.Clear(); order.Clear(); stage.Clear(); gone.Clear(); toRead.Clear();
            foreach (var m in copies) if (m != null) Destroy(m);
            copies.Clear(); cars.Clear(); all.Clear(); nearLie.Clear(); Standing = 0; nextCars = 0f; replaying = false;
        }

        // ================================================================== what a loose piece is drawn with
        static readonly Stack<KnockShell> signShells = new Stack<KnockShell>(), kitShells = new Stack<KnockShell>();
        /// <summary>How many of each are kept ready.</summary>
        const int Ready = 6;

        /// <summary>An empty one, made on a quiet frame (<see cref="Update"/>) or, when all are out, now.</summary>
        KnockShell NewShell(bool kit)
        {
            var s = new KnockShell { kit = kit, go = new GameObject("Knocked") };
            s.go.transform.SetParent(transform, false);
            s.inner = new GameObject("mesh").transform; s.inner.SetParent(s.go.transform, false);
            s.filter = s.inner.gameObject.AddComponent<MeshFilter>(); s.view = s.inner.gameObject.AddComponent<MeshRenderer>();
            if (!kit) s.mesh = new Mesh { name = "KnockPiece" };
            Plain(s.view, kit); s.go.SetActive(false);
            return s;
        }
        KnockShell Shell(bool kit)
        {
            var pool = kit ? kitShells : signShells;
            while (pool.Count > 0) { var s = pool.Pop(); if (s.go != null) return s; }
            return NewShell(kit);
        }

        static void Drop(KnockPiece p)
        {
            if (p == null) return;
            var s = p.shell; p.shell = null; p.go = null; p.mesh = null;
            if (s == null || s.go == null) return;
            var pool = s.kit ? kitShells : signShells;
            if (pool.Count >= 24) { Destroy(s.go); if (s.mesh != null) Destroy(s.mesh); return; }
            s.go.SetActive(false); pool.Push(s);
        }

        // ================================================================== finding them
        /// <summary>A worker thread: the tile's arrays, before a mesh is made of them.</summary>
        static void OnRead(CityTileCache.Decoded d)
        {
            if (!on || d == null || d.error != null || d.trees == null || d.trees.tt == null) return;
            try
            {
                var o = new Read(); var a = d.trees.signals;
                if (a != null && a.subs == 1) KnockFind.Stops(a.v, a.col, a.n, a.idx[0], a.idxN[0], o.stops);
                a = d.trees.guide;
                if (a != null && a.subs == 1) KnockFind.Signs(a.v, a.n, a.idx[0], a.idxN[0], d.trees.tt.signs, d.tm.origin, o.signs);
                read[CityWorld.KnockKey(d.tx, d.tz)] = o;
            }
            catch (System.Exception e) { Debug.LogWarning("[Knock] tile " + d.tx + "," + d.tz + ": " + e.Message); }
        }

        /// <summary>A tile's signs have their meshes and are about to be drawn: what was knocked down before is blanked again first.</summary>
        static void OnSigns(long key, CityTrees.TreeTile tt)
        {
            if (!on || !Application.isPlaying || tt == null) return;
            Wake();
            read.TryRemove(key, out var r);
            me.Signs(key, tt.signals, tt.signs, r);
        }

        void Signs(long key, CitySignals.SignalTile sig, CitySigns.SignTile sgn, Read r)
        {
            var go = CityWorld.Active != null ? CityWorld.Active.KnockTile(key) : null;
            if (go == null) return;
            var set = SetOf(key, go);
            foreach (var t in set.signs) if (!t.down) Off(t);
            set.signs.Clear();
            var stops = r != null ? r.stops : null; var signs = r != null ? r.signs : null;
            if (r == null)   // (a tile built live, or the row was put on after it stood: read off its meshes)
            {
                stops = new List<KnockFind.Found>(); signs = new List<KnockFind.Found>();
                if (sig != null && sig.mesh != null && sig.mesh.isReadable) { var ix = sig.mesh.GetIndices(0); KnockFind.Stops(sig.mesh.vertices, sig.mesh.colors32, sig.mesh.vertexCount, ix, ix.Length, stops); }
                if (sgn != null && sgn.guideMesh != null && sgn.guideMesh.isReadable) { var ix = sgn.guideMesh.GetIndices(0); KnockFind.Signs(sgn.guideMesh.vertices, sgn.guideMesh.vertexCount, ix, ix.Length, sgn, go.transform.position, signs); }
            }
            if (sig != null && sig.mesh != null) foreach (var f in stops) Stand(set.signs, f, sig.mesh, go, CitySignals.StaticMaterial(), key);
            if (sgn != null && sgn.guideMesh != null) foreach (var f in signs) Stand(set.signs, f, sgn.guideMesh, go, CitySigns.GuideMaterial(), key);
        }

        void Stand(List<KnockThing> into, in KnockFind.Found f, Mesh mesh, GameObject go, Material mat, long key)
        {
            var o = go.transform.position;
            var t = new KnockThing
            {
                kind = f.kind, tile = key, mesh = mesh, root = go.transform, tileGo = go, mats = new[] { mat }, foot = o + f.foot, foot2 = o + f.foot2, two = f.two, height = f.height,
                runs = new[] { new KnockRun { start = f.start, count = f.count, sub = 0 } },
            };
            into.Add(t);
            if (gone.Contains(Name(t))) { t.down = true; KnockCut.Hide(t); }
            else Add(t);
        }

        static void OnTile(CityWorld.TileTiming q)
        {
            if (!on || !Application.isPlaying || CityWorld.Active == null) return;
            Wake();
            long key = CityWorld.KnockKey(q.tx, q.tz);
            me.Kit(key, CityWorld.Active.KnockTile(key));
        }

        /// <summary>The tile's mailboxes and bins.</summary>
        void Kit(long key, GameObject go)
        {
            if (go == null) return;
            var set = SetOf(key, go);
            if (set.kit.Count > 0) return;
            List<Collider> boxes = null;
            CityPropKit.KnockPieces(go, (kind, m, at) =>
            {
                CityPropKit.KnockMesh(kind, out var mesh, out _);
                float h = mesh != null ? mesh.bounds.max.y * ((Vector3)m.GetColumn(1)).magnitude : 1.1f;
                var t = new KnockThing { kind = kind == CityPropKit.Mailbox ? KnockKind.Mailbox : KnockKind.Bin, tile = key, tileGo = go, kitKind = kind, at = m, foot = m.GetColumn(3), height = Mathf.Max(0.6f, h), radius = kind == CityPropKit.Mailbox ? 0.08f : 0.26f };
                if (kind != CityPropKit.Mailbox)
                {
                    if (boxes == null) { boxes = new List<Collider>(); var pc = go.transform.Find("PropColliders"); if (pc != null) pc.GetComponentsInChildren(boxes); }
                    var mine = new List<Collider>();
                    foreach (var b in boxes) if (b != null && Flat(b.transform.position - t.foot) < 0.45f * 0.45f) mine.Add(b);
                    t.off = mine.ToArray();
                }
                set.kit.Add(t);
            });
            if (set.kit.Count > 0) WarmKit(set.kit[0].kitKind);
            foreach (var t in set.kit)
                if (gone.Contains(Name(t))) { t.down = true; CityPropKit.KnockTake(go, t.kitKind, t.at, t.foot, false); Colliders(t, false); }
                else Add(t);
        }

        TileSet SetOf(long key, GameObject go)
        {
            if (tiles.TryGetValue(key, out var s))
            {
                if (s.go == go) return s;
                Leave(s);
                s.go = go; s.signs.Clear(); s.kit.Clear();
                return s;
            }
            s = new TileSet { go = go };
            tiles[key] = s; order.Add(key);
            return s;
        }

        void Leave(TileSet s)
        {
            foreach (var t in s.signs) if (!t.down) Off(t);
            foreach (var t in s.kit) if (!t.down) Off(t);
        }

        // ------------------------------------------------------------------ signs that are objects of their own (the drag strip's two on the boulevard)
        static readonly List<KnockThing> owned = new List<KnockThing>();
        /// <summary>A sign on two posts that is an object of its own, its mesh readable: it gives way like the city's. Before or after the scene is gathered.</summary>
        public static void StandOwn(Renderer r, Vector3 foot, Vector3 foot2, float height)
        {
            owned.RemoveAll(q => q.own == null);
            var t = new KnockThing { kind = KnockKind.RoadSign, own = r, mats = r.sharedMaterials, foot = foot, foot2 = foot2, two = true, height = height };
            owned.Add(t); if (on && me != null) { me.stage.Add(t); me.Add(t); }
        }

        /// <summary>A stage's own signs (its one sign mesh) and what stands in the town as an object of its own.</summary>
        void GatherScene()
        {
            foreach (var t in stage) if (!t.down) Off(t);
            stage.Clear();
            foreach (var f in FindObjectsByType<MeshFilter>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                string n = f.name;
                if (n == "SideSigns")
                {
                    var r = f.GetComponent<MeshRenderer>();
                    if (f.sharedMesh == null || r == null) continue;
                    if (!f.sharedMesh.isReadable || r.isPartOfStaticBatch) { Unreadable++; Debug.Log("[Knock] " + f.gameObject.scene.name + "'s signs are part of a bigger batch in this build: they stay as they were"); continue; }
                    // a copy of its own: the scene's mesh outlives a restart, and a sign cut out of it would be missing in the next race
                    if (!f.sharedMesh.name.EndsWith(Mine)) { var own = Instantiate(f.sharedMesh); own.name = f.sharedMesh.name + Mine; f.sharedMesh = own; copies.Add(own); }
                    KnockFind.Quads(f.sharedMesh, f.transform, r.sharedMaterials, stage);
                }
                else if (n.StartsWith("MechanicDrum"))
                {
                    var r = f.GetComponent<MeshRenderer>();
                    if (f.sharedMesh == null || r == null || r.isPartOfStaticBatch) continue;
                    var b = r.bounds;
                    stage.Add(new KnockThing { kind = KnockKind.Drum, own = r, mats = r.sharedMaterials, foot = new Vector3(b.center.x, b.min.y, b.center.z), height = b.size.y, radius = b.extents.x, off = f.GetComponents<Collider>() });
                }
            }
            foreach (var t in owned) if (t.own != null && !t.down) stage.Add(t);
            foreach (var t in stage) Add(t);
            // the first look into a scene's mesh is the dear one: it is had now
            foreach (var t in stage) if (t.mesh != null) { var s = Shell(false); verts.Clear(); mats.Clear(); KnockCut.Copy(t, Vector3.zero, verts, mats, s.mesh); t.kept = null; signShells.Push(s); break; }
            if (stage.Count > 0) Debug.Log("[Knock] " + stage.Count + " signs and drums of this place can be knocked down");
        }

        /// <summary>The row was put on in the middle of a drive: the tiles that stand are asked, two a frame.</summary>
        void GatherLive()
        {
            var w = CityWorld.Active;
            if (w == null) return;
            w.KnockKeys(keys);
            toRead.Clear();
            foreach (var k in keys) toRead.Enqueue(k);
        }

        static (int, int, byte) Name(KnockThing t) => (Mathf.RoundToInt(t.foot.x * 4f), Mathf.RoundToInt(t.foot.z * 4f), (byte)t.kind);
        static long CellOf(float x, float z) => ((long)Mathf.FloorToInt(x / Cell) << 32) ^ (uint)Mathf.FloorToInt(z / Cell);
        static float Flat(Vector3 a) => a.x * a.x + a.z * a.z;

        /// <summary>Does a sign, a mailbox or a bin stand within this of the line from a to b, on the map (who stands at the roadside, and what he looks at)?</summary>
        public static bool Between(Vector3 a, Vector3 b, float side)
        {
            if (!on || me == null || me.cells.Count == 0) return false; a.y = b.y = 0f; Vector3 d = b - a; float long2 = Mathf.Max(0.01f, d.sqrMagnitude);
            bool By(Vector3 p) { p.y = 0f; return (p - a - d * Mathf.Clamp01(Vector3.Dot(p - a, d) / long2)).sqrMagnitude < side * side; }
            var seen = new HashSet<long>(); int n = Mathf.CeilToInt(Mathf.Sqrt(long2) / (Cell * 0.5f)) + 1;
            for (int i = 0; i <= n; i++) for (int x = -1; x <= 1; x++) for (int z = -1; z <= 1; z++)
            {
                var at = a + d * (i / (float)n); long c = CellOf(at.x + x * Cell, at.z + z * Cell); if (!seen.Add(c) || !me.cells.TryGetValue(c, out var l)) continue;
                foreach (var t in l) if (!t.down && (By(t.foot) || t.two && (By(t.foot2) || By((t.foot + t.foot2) * 0.5f)))) return true;
            }
            return false;
        }

        void Add(KnockThing t)
        {
            Put(t, t.foot);
            if (t.two && CellOf(t.foot.x, t.foot.z) != CellOf(t.foot2.x, t.foot2.z)) Put(t, t.foot2);
            Standing++;
        }
        void Put(KnockThing t, Vector3 at)
        {
            long c = CellOf(at.x, at.z);
            if (!cells.TryGetValue(c, out var l)) cells[c] = l = new List<KnockThing>(2);
            l.Add(t);
        }
        void Off(KnockThing t)
        {
            Take(t, t.foot); if (t.two) Take(t, t.foot2);
            Standing--;
        }
        void Take(KnockThing t, Vector3 at)
        {
            long c = CellOf(at.x, at.z);
            if (!cells.TryGetValue(c, out var l)) return;
            l.Remove(t);
            if (l.Count == 0) cells.Remove(c);
        }

        static void Colliders(KnockThing t, bool stand) { if (t.off != null) foreach (var c in t.off) if (c != null) c.enabled = stand; }

        // ================================================================== a frame
        void Update()
        {
            if (!on) return;
            sound?.Ready();
            if (!camWarm && ChaseCamera.Active != null) { camWarm = true; ChaseCamera.Active.AddTrauma(0f); CarFeel.Knock(null, 0f, 0f); }
            if (signShells.Count < Ready) signShells.Push(NewShell(false)); else if (kitShells.Count < Ready) kitShells.Push(NewShell(true));
            for (int i = 0; i < 2 && toRead.Count > 0; i++)
            {
                long k = toRead.Dequeue(); var w = CityWorld.Active;
                var go = w != null ? w.KnockTile(k) : null;
                if (go == null) continue;
                Signs(k, w.KnockSignals(k), w.KnockSigns(k), null); Kit(k, go);
            }
            // one tile a frame: is it still there?
            if (order.Count > 0)
            {
                sweep = (sweep + 1) % order.Count; long k = order[sweep]; var s = tiles[k];
                if (s.go == null) { Leave(s); tiles.Remove(k); order[sweep] = order[order.Count - 1]; order.RemoveAt(order.Count - 1); }
            }
            float a = Mathf.Clamp01((Time.time - Time.fixedTime) / Mathf.Max(1e-4f, Time.fixedDeltaTime));
            for (int i = 0; i < moving.Count; i++) moving[i].Show(a);
            // one lying thing a frame: too far to see?
            if (lying.Count > 0)
            {
                var cam = Camera.main; var p = lying[Time.frameCount % lying.Count];
                if (cam != null && p.go != null) { bool near = (cam.transform.position - p.p).sqrMagnitude < HideM * HideM; if (p.go.activeSelf != near) p.go.SetActive(near); }
            }
            Slides();
        }

        void Slides()
        {
            if (sound == null) return;
            int k = 0;
            for (int i = 0; i < moving.Count && k < sound.Slides; i++) if (moving[i].slide > 0.8f) { sound.Slide(k++, moving[i].slide, moving[i].p, Time.deltaTime); }
            for (; k < sound.Slides; k++) sound.Slide(k, 0f, Vector3.zero, Time.deltaTime);
        }

        void FixedUpdate()
        {
            if (!on || Time.timeScale <= 0f && !RaceReplay.Playing) return;
            testMs = 0.0; double t0 = Now, a = 0.0, b = 0.0; long wall = System.Diagnostics.Stopwatch.GetTimestamp(); int gc = Clock != null ? System.GC.CollectionCount(0) : 0;
            Replay();
            if (Standing > 0 || moving.Count > 0 || lying.Count > 0)
            {
                Cars(Time.fixedDeltaTime); a = Now - t0;
                for (int i = 0; i < all.Count; i++) if (Flat(all[i].vel) > 0.5f * 0.5f) Meet(all[i], Time.fixedDeltaTime);
                b = Now - t0 - testMs;
                Step(Time.fixedDeltaTime);
            }
            double c = StepMs = Now - t0 - testMs;
            StepsOf[c < 0.05 ? 0 : c < 0.1 ? 1 : c < 0.2 ? 2 : c < 0.5 ? 3 : c < 1.0 ? 4 : c < 2.0 ? 5 : c < 5.0 ? 6 : 7]++;
            if (c > WorstStepMs) { WorstStepMs = c; WorstStepWhat = $"the cars {a:0.00}, meeting {b - a:0.00}, {moving.Count} moving {c - b:0.00}"; }
            if (Clock == null) return;
            double w = (System.Diagnostics.Stopwatch.GetTimestamp() - wall) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            if (w > WorstWallMs) { WorstWallMs = w; WorstWallWhat = $"{w:0.0} ms on the wall's clock, of these {c:0.00} its own work, {System.GC.CollectionCount(0) - gc} garbage collections in it"; }
        }

        /// <summary>A replay starts, or goes back: everything stands again, and its cars knock it down again.</summary>
        void Replay()
        {
            bool p = RaceReplay.Playing; float t = p ? RaceReplay.Instance.ReplayTime : 0f;
            if (p && (!replaying || t < replayWas - 0.5f)) RestoreAll();
            replaying = p; replayWas = t;
        }

        /// <summary>Who drives here: the race's field, the city's, the car he is in. Their managers know them; nothing is searched for.</summary>
        void Who()
        {
            var rm = RaceManager.Instance; var city = CityMode.Instance;
            var mine = PlayerCarInput.Active != null ? PlayerCarInput.Active.Car : null;
            // (a replay, a tour: nobody is at the wheel, and it is still his car)
            if (mine == null && rm != null) mine = rm.playerCar;
            if (mine == null && city != null) mine = city.player;
            for (int i = cars.Count - 1; i >= 0; i--) if (cars[i].car == null) cars.RemoveAt(i);
            In(mine);
            if (rm != null) { In(rm.playerCar); for (int i = 0; i < rm.allCars.Count; i++) In(rm.allCars[i]); }
            if (city != null) { In(city.player); for (int i = 0; i < city.aiCars.Count; i++) In(city.aiCars[i]); }
            for (int i = 0; i < cars.Count; i++) cars[i].player = cars[i].car == mine;
        }
        void In(CarController c)
        {
            if (c == null) return;
            for (int i = 0; i < cars.Count; i++) if (cars[i].car == c) return;
            var body = c.GetComponent<CarBody>(); var rb = c.GetComponent<Rigidbody>();
            var box = body != null && body.box != null ? body.box : c.GetComponentInChildren<BoxCollider>();
            if (rb != null && box != null) cars.Add(new KnockCar { car = c, rb = rb, tr = box.transform, box = box, resp = c.GetComponent<CollisionResponder>() });
        }

        /// <summary>A car of the traffic: off its lane as any other, on its lane only for what lies about.</summary>
        void Loose(Rigidbody rb, BoxCollider box, bool offLane)
        {
            if (rb == null || box == null || offLane && rb.linearVelocity.sqrMagnitude < 0.25f) return;
            if (used == spare.Count) spare.Add(new KnockCar());
            var k = spare[used++];
            if (k.rb != rb) { k.rb = rb; k.tr = box.transform; k.box = box; k.car = null; k.resp = null; k.player = false; k.hasWas = false; }
            k.lane = !offLane; Pose(k, step); all.Add(k);
        }
        System.Action<Rigidbody, BoxCollider, bool> loose; int used; float step;

        /// <summary>The racers and the player (asked for twice a second), and the traffic that left its lane.</summary>
        void Cars(float dt)
        {
            if (Time.unscaledTime >= nextCars) { nextCars = Time.unscaledTime + 0.5f; Who(); }
            all.Clear(); used = 0; step = dt; loose ??= Loose;
            for (int i = 0; i < cars.Count; i++) { var k = cars[i]; if (k.car != null && k.car.isActiveAndEnabled) { Pose(k, dt); all.Add(k); } }
            // the lanes only where he can see something lie or slide: round the player, and only then
            Vector3 here = default; bool near = false;
            if (moving.Count > 0 || lying.Count > 0) foreach (var k in cars) if (k.player && k.rb != null) { here = k.rb.position; near = true; }
            if (CityTraffic.Instance != null) CityTraffic.Instance.KnockLoose(loose, here, near ? 90f : 0f);
            if (TrafficSystem.Instance != null) TrafficSystem.Instance.KnockLoose(loose, here, near ? 90f : 0f);
            // of what lies about only the near part is asked for by the cars, looked up five times a second
            if (lying.Count == 0) { if (nearLie.Count > 0) nearLie.Clear(); }
            else if (Time.unscaledTime >= nextLie)
            {
                nextLie = Time.unscaledTime + 0.2f; nearLie.Clear();
                for (int i = 0; i < lying.Count; i++) if (!near || Flat(lying[i].p - here) < 130f * 130f) nearLie.Add(lying[i]);
            }
        }

        /// <summary>(Public for the tests: they ask with the same box.)</summary>
        public static void Pose(KnockCar k, float dt)
        {
            var s = k.tr.lossyScale;
            k.half = Vector3.Scale(k.box.size, s) * 0.5f;
            // the body's own place, not the drawn one between two steps
            Vector3 local = k.rb.transform.InverseTransformPoint(k.tr.TransformPoint(k.box.center));
            k.rot = k.rb.rotation * (Quaternion.Inverse(k.rb.transform.rotation) * k.tr.rotation);
            k.pos = k.rb.position + k.rb.rotation * Vector3.Scale(local, k.rb.transform.lossyScale);
            if (!k.rb.isKinematic) k.vel = k.rb.linearVelocity;
            else
            {
                k.vel = k.hasWas ? (k.pos - k.was) / dt : Vector3.zero;
                if (k.vel.sqrMagnitude > 130f * 130f) k.vel = Vector3.zero;   // (put somewhere else)
            }
            k.was = k.pos; k.hasWas = true;
        }

        // ================================================================== the hit
        void Meet(KnockCar k, float dt)
        {
            Vector3 go = k.vel * dt;
            float reach = Mathf.Sqrt(k.half.x * k.half.x + k.half.z * k.half.z) + 0.4f;
            float x0 = Mathf.Min(k.pos.x, k.pos.x + go.x) - reach, x1 = Mathf.Max(k.pos.x, k.pos.x + go.x) + reach;
            float z0 = Mathf.Min(k.pos.z, k.pos.z + go.z) - reach, z1 = Mathf.Max(k.pos.z, k.pos.z + go.z) + reach;
            int a0 = Mathf.FloorToInt(x0 / Cell), a1 = Mathf.FloorToInt(x1 / Cell), b0 = Mathf.FloorToInt(z0 / Cell), b1 = Mathf.FloorToInt(z1 / Cell);
            var inv = Quaternion.Inverse(k.rot); Vector3 lv = inv * go;
            if (!k.lane) for (int a = a0; a <= a1; a++)
                for (int b = b0; b <= b1; b++)
                {
                    if (!cells.TryGetValue(((long)a << 32) ^ (uint)b, out var l)) continue;
                    for (int i = l.Count - 1; i >= 0 && i < l.Count; i--)
                    {
                        var t = l[i];
                        if (Touch(k, t, t.foot, inv, lv, out Vector3 at) || t.two && Touch(k, t, t.foot2, inv, lv, out at)) Knock(k, t, at);
                    }
                }
            // what lies about is kicked, and costs nothing
            if (nearLie.Count > 0 && k.vel.sqrMagnitude > (KnockPiece.AtCurb ? 0.25f : 9f))   // (from walking pace on: a street name set lies 87 cm high until it is pressed flat)
                for (int i = nearLie.Count - 1; i >= 0; i--)
                {
                    var p = nearLie[i];
                    if (p.moving || p.go == null) { nearLie.RemoveAt(i); continue; }   // (on its way again, or put away)
                    float far = KnockPiece.AtCurb ? reach + p.size : reach;
                    if (Flat(p.p - k.pos) > far * far || Time.time - p.born < 0.8f) continue;
                    Vector3 q = inv * (p.p - k.pos);
                    // (any part of it: a car that took a sign by its end only drove through it, and it did not stir)
                    if (KnockPiece.AtCurb) { if (moving.Count >= MostMoving || !p.Before(k, inv)) continue; }
                    else if (Mathf.Abs(q.x) > k.half.x + 0.1f || Mathf.Abs(q.z) > k.half.z + (KnockPiece.GoesUnder ? 0.5f : 0.1f) || Mathf.Abs(q.y) > k.half.y + 1f || moving.Count >= MostMoving) continue;
                    nearLie.RemoveAt(i); lying.Remove(p); moving.Add(p); p.moving = true; p.still = 0f; p.born = Time.time;
                    if (p.go != null && !p.go.activeSelf) p.go.SetActive(true);
                    float h = Hash(p.p, 7);
                    if (KnockPiece.GoesUnder) p.Go(k);
                    else { p.v += new Vector3(k.vel.x, 0f, k.vel.z) * (0.18f + 0.15f * h) + Vector3.up * 0.5f; p.w += Vector3.up * ((h - 0.5f) * 5f); }
                    Sound().Land(p.voice, Mathf.Min(6f, k.vel.magnitude * 0.3f), p.p);
                    if (k.player && !RaceReplay.Playing)
                    {   // under his own wheels it is felt: a short clank, a small shake, no force on the car
                        if (ChaseCamera.Active != null) ChaseCamera.Active.AddTrauma(0.10f);
                        CarFeel.Knock(k.car, 0.18f, Mathf.Sign(q.x));
                    }
                }
        }

        /// <summary>Does the car's box, moved on by one step, meet this foot? <paramref name="at"/>: where on it, in its own frame.</summary>
        static bool Touch(KnockCar k, KnockThing t, Vector3 foot, Quaternion inv, Vector3 lv, out Vector3 at)
        {
            at = default;
            if (k.pos.y - k.half.y > foot.y + t.height || k.pos.y + k.half.y < foot.y) return false;
            Vector3 a = inv * (new Vector3(foot.x, k.pos.y, foot.z) - k.pos);
            float hx = k.half.x + t.radius, hz = k.half.z + t.radius, t0 = 0f, t1 = 1.15f;   // (a hair more than the step: the engine moves on before it draws)
            for (int ax = 0; ax < 2; ax++)
            {
                float s = ax == 0 ? a.x : a.z, d = ax == 0 ? -lv.x : -lv.z, h = ax == 0 ? hx : hz;
                if (Mathf.Abs(d) < 1e-6f) { if (Mathf.Abs(s) > h) return false; continue; }
                float u0 = (-h - s) / d, u1 = (h - s) / d;
                if (u0 > u1) (u0, u1) = (u1, u0);
                t0 = Mathf.Max(t0, u0); t1 = Mathf.Min(t1, u1);
                if (t0 > t1) return false;
            }
            at = new Vector3(a.x - lv.x * t0, 0f, a.z - lv.z * t0);
            return true;
        }

        void Knock(KnockCar k, KnockThing t, Vector3 at)
        {
            double t0 = Now;
            Off(t);
            var spec = KnockSpec.Of(t.kind);
            Vector3 fwd = new Vector3(k.vel.x, 0f, k.vel.z); float V = fwd.magnitude; fwd /= Mathf.Max(V, 1e-3f);
            t.down = true; gone.Add(Name(t));
            Colliders(t, false);
            var p = Loose(t, spec); double a = Now - t0, b = a;
            if (p != null)
            {
                // aside, to the side of the car it was met on
                Vector3 mine = k.rot * new Vector3(Mathf.Clamp(at.x / Mathf.Max(0.1f, k.half.x), -1f, 1f), 0f, 0f);
                mine.y = 0f;
                float h = Hash(t.foot, 1) - 0.5f, h2 = Hash(t.foot, 2);
                Vector3 n = (fwd + mine * 0.32f + Vector3.Cross(Vector3.up, fwd) * (h * 0.14f)).normalized;
                Vector3 face = k.pos + k.rot * new Vector3(at.x, 0f, at.z);
                float y = Mathf.Max(t.foot.y + 0.22f, Mathf.Min(k.pos.y - k.half.y + 0.36f, t.foot.y + t.height * 0.55f));
                Vector3 point = new Vector3(face.x, y, face.z);
                if (V < GentleMps)
                {
                    p.v = n * (V * 0.5f); p.w = Vector3.Cross(Vector3.up, n) * (0.7f + 0.3f * V);
                }
                else
                {
                    p.Strike(n, V * 1.12f, new Vector3(p.p.x, y, p.p.z));
                    // struck low, a big sheet on two posts mostly turns, and falls where it stood: it goes along at least so much with the car
                    float along = Vector3.Dot(p.v, n), least = V * (t.two ? 0.62f : 0.5f);
                    if (along < least) p.v += n * (least - along);
                    p.v += Vector3.up * Mathf.Min(1.5f, 0.35f + 0.03f * V) * (0.7f + 0.6f * h2);
                    p.w += Vector3.up * ((at.x > 0f ? 1f : -1f) * (0.8f + 0.05f * V) * (0.5f + h2)) + fwd * (h * 2f);
                }
                p.start = p.p; p.by = k.rb;
                if (moving.Count >= MostMoving) Rest();
                moving.Add(p);
            }
            // the car: a price, a tug, a jolt, a scuff - once
            float lost = 0f;
            bool live = !RaceReplay.Playing && !k.rb.isKinematic;
            if (live)
            {
                lost = V < GentleMps ? V * 0.1f : spec.Loss(V, k.rb.mass, t.two);
                k.rb.AddForce(-fwd * lost, ForceMode.VelocityChange);
                if (V > GentleMps && at.z > 0f)
                {
                    float pull = Mathf.Clamp(at.x / Mathf.Max(0.1f, k.half.x), -1f, 1f) * Mathf.Min(0.12f, lost * 0.055f);
                    k.rb.AddTorque(Vector3.up * pull, ForceMode.VelocityChange);
                }
                double book = Now; Book(k, t, at, V); HitParts[4] = Now - book;
            }
            b = Now - t0;
            Sound().Hit(spec.voice, V, t.foot + Vector3.up, k.player); double c = Now - t0;
            if (k.player && live)
            {
                float hard = Mathf.InverseLerp(3f, 30f, V);
                if (ChaseCamera.Active != null) ChaseCamera.Active.AddTrauma(Mathf.Lerp(0.16f, 0.42f, hard) * (t.kind == KnockKind.Mailbox ? 0.85f : 1f));
                CarFeel.Knock(k.car, Mathf.Lerp(0.25f, 0.65f, hard), Mathf.Sign(at.x));
            }
            LastHitMs = Now - t0; HitParts[0] = a; HitParts[1] = b - a; HitParts[2] = c - b; HitParts[3] = LastHitMs - c;
            if (LastHitMs > WorstHitMs) { WorstHitMs = LastHitMs; WorstHitWhat = $"{t.kind}: the loose piece {a:0.00}, push and damage {b - a:0.00}, sound {c - b:0.00}, camera and pad {LastHitMs - c:0.00}"; }
            if (Knocked != null) { double h = Now; Knocked(k, t, p, V, lost); testMs += Now - h; }   // (what a test does with it is no cost of the hit's)
        }

        /// <summary>What it did to the car, in the car's own book of the drive (VISUAL ONLY and DAMAGE OFF are asked there).</summary>
        static void Book(KnockCar k, KnockThing t, Vector3 at, float V)
        {
            if (k.resp == null || k.resp.Damage == null || V < 8f) return;
            bool end = Mathf.Abs(Mathf.Abs(at.z) - k.half.z) < Mathf.Abs(Mathf.Abs(at.x) - k.half.x) + 0.05f;
            int zone = end ? (at.z > 0f ? DamageModel.ZFront : DamageModel.ZRear) : DamageModel.ZSide;
            float s = at.x / Mathf.Max(0.1f, k.half.x);
            int side = end && Mathf.Abs(s) < 0.35f ? 0 : s < 0f ? -1 : 1;
            // the lamp: from about 45 mph, met on that corner, one hit in seven rising to one in three
            bool lamp = end && Mathf.Abs(s) > 0.5f && V > 20f && Hash(t.foot, 5) < Mathf.Lerp(0.14f, 0.33f, Mathf.InverseLerp(20f, 45f, V));
            k.resp.Damage.Knock(zone, side, lamp, Time.time, t.kind == KnockKind.Mailbox ? "Mailbox" : t.kind == KnockKind.Bin ? "LitterBin" : t.kind == KnockKind.Drum ? "Drum" : "SignPost", new Vector3(end ? at.x : Mathf.Sign(at.x) * k.half.x, -0.22f * k.half.y, end ? Mathf.Sign(at.z) * k.half.z : at.z),
                end ? new Vector3(0f, 0f, -Mathf.Sign(at.z)) : new Vector3(-Mathf.Sign(at.x), 0f, 0f), Mathf.Lerp(0.012f, 0.03f, Mathf.InverseLerp(8f, 32f, V)) * (t.kind == KnockKind.Bin || t.kind == KnockKind.Drum ? 0.6f : 1f));
        }

        // ================================================================== the loose piece
        static readonly List<Vector3> verts = new List<Vector3>();
        static readonly List<Material> mats = new List<Material>();

        KnockPiece Loose(KnockThing t, in KnockSpec spec)
        {
            var p = new KnockPiece { thing = t, mass = spec.massKg, voice = spec.voice, moving = true, born = Time.time };
            Vector3 foot = t.two ? (t.foot + t.foot2) * 0.5f : t.foot;
            Vector3 mid = foot + Vector3.up * (t.height * spec.com);
            verts.Clear(); mats.Clear();
            var s = p.shell = Shell(t.mesh == null); var g = p.go = s.go; p.tr = g.transform;
            if (t.mesh != null)
            {
                Vector3 local = t.root.InverseTransformPoint(mid);
                // (over the middle of what it is, not over its post: a sign's face stands before it)
                bool any = KnockCut.Copy(t, local, verts, mats, s.mesh);
                KnockCut.Hide(t);
                if (!any) { Drop(p); return null; }
                p.mesh = s.mesh; s.filter.sharedMesh = s.mesh;
                if (mats.Count == 1) s.view.sharedMaterial = mats[0]; else s.view.SetSharedMaterials(mats);
                p.q = t.root.rotation; p.pts = KnockPiece.Points(verts, local, t.root.InverseTransformPoint(t.foot), t.height);
            }
            else
            {
                Mesh m; Material[] mm; Matrix4x4 x;
                if (t.own != null) { m = t.own.GetComponent<MeshFilter>().sharedMesh; mm = t.mats; x = t.own.transform.localToWorldMatrix; t.own.enabled = false; }
                else { if (!CityPropKit.KnockMesh(t.kitKind, out m, out mm)) { Drop(p); return null; } x = t.at; CityPropKit.KnockTake(t.tileGo, t.kitKind, t.at, t.foot, false); }
                p.mesh = m; p.q = x.rotation;
                s.inner.localPosition = Quaternion.Inverse(p.q) * ((Vector3)x.GetColumn(3) - mid); s.inner.localScale = x.lossyScale;
                s.filter.sharedMesh = m; s.view.sharedMaterials = mm;
                var b = m.bounds; var inv = Quaternion.Inverse(p.q);
                for (int i = 0; i < 8; i++) verts.Add(inv * (x.MultiplyPoint3x4(b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f))) - mid));
                p.pts = KnockPiece.Points(verts, Vector3.zero, inv * (t.foot - mid), t.height, t.kind == KnockKind.Bin);
            }
            p.p = p.p0 = mid; p.q0 = p.q;
            Vector3 lo = Vector3.zero, hi = Vector3.zero;
            foreach (var a in p.pts) { lo = Vector3.Min(lo, a); hi = Vector3.Max(hi, a); p.size = Mathf.Max(p.size, a.magnitude); }
            Vector3 e = Vector3.Max(hi - lo, Vector3.one * 0.15f);
            p.inertia = new Vector3(e.y * e.y + e.z * e.z, e.x * e.x + e.z * e.z, e.x * e.x + e.y * e.y) * (p.mass / 12f);
            p.drag = 0.5f * 1.2f * 1.1f * spec.area * 0.6f / p.mass;   // (it tumbles: six tenths of its face on average)
            p.Show(1f); g.SetActive(true);
            return p;
        }

        static void Plain(MeshRenderer r, bool shadow)
        {
            r.shadowCastingMode = shadow ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = shadow;
            r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off; r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            if (!shadow) SunShadows.Exclude(r.gameObject);
        }

        void Step(float dt)
        {
            for (int i = moving.Count - 1; i >= 0; i--)
            {
                var p = moving[i];
                if (!p.Step(dt, all)) { moving.RemoveAt(i); Drop(p); continue; }
                if (p.bounce > 1.2f) Sound().Land(p.voice, p.bounce, p.p);
                if (p.still > 0.35f || Time.time - p.born > 14f && p.onGround) { moving.RemoveAt(i); Lay(p); }
            }
        }

        void Lay(KnockPiece p)
        {
            p.moving = false; p.v = p.w = Vector3.zero; p.p0 = p.p; p.q0 = p.q; p.slide = 0f; p.Show(1f);
            lying.Add(p); nextLie = 0f;
            if (lying.Count <= MostLying) return;
            // too many: the one that lies farthest from him is put away for good (its place stays empty till the next load)
            Vector3 here = p.p; foreach (var k in cars) if (k.player && k.rb != null) here = k.rb.position;
            int far = 0; for (int i = 1; i < lying.Count; i++) if (Flat(lying[i].p - here) > Flat(lying[far].p - here)) far = i;
            Drop(lying[far]); lying.RemoveAt(far);
        }

        /// <summary>One more than may move at once: the one that is nearest to its rest is brought there now (no more than twenty steps: this frame has the hit to pay too).</summary>
        void Rest()
        {
            int at = 0; float least = float.MaxValue;
            for (int i = 0; i < moving.Count; i++) { float e = moving[i].v.sqrMagnitude + (moving[i].onGround ? 0f : 400f); if (e < least) { least = e; at = i; } }
            var p = moving[at]; moving.RemoveAt(at);
            for (int i = 0; i < 20 && p.still <= 0.2f; i++) if (!p.Step(0.04f, none)) { Drop(p); return; }
            Lay(p);
        }
        static readonly List<KnockCar> none = new List<KnockCar>();

        /// <summary>Everything stands where it stood.</summary>
        public void RestoreAll()
        {
            foreach (var p in moving) Drop(p);
            foreach (var p in lying) Drop(p);
            moving.Clear(); lying.Clear(); gone.Clear();
            void Up(List<KnockThing> l)
            {
                foreach (var t in l)
                {
                    if (!t.down) continue;
                    if (t.mesh != null) KnockCut.Show(t);
                    else if (t.own != null) t.own.enabled = true;
                    else if (t.kitKind != 0 && t.tileGo != null) CityPropKit.KnockTake(t.tileGo, t.kitKind, t.at, t.foot, true);
                    Colliders(t, true);
                    t.down = false; Add(t);
                }
            }
            foreach (var s in tiles.Values) { if (s.go == null) continue; Up(s.signs); Up(s.kit); }
            Up(stage);
        }

        KnockSound Sound() => sound ??= new KnockSound(transform);

        static float Hash(Vector3 a, int salt)
        {
            unchecked
            {
                uint h = (uint)(Mathf.RoundToInt(a.x * 8f) * 374761393 + Mathf.RoundToInt(a.z * 8f) * 668265263 + salt * 1274126177) + 1442695041u;
                h = (h ^ (h >> 13)) * 1274126177u; h ^= h >> 16;
                return (h & 0xFFFFFF) / 16777216f;
            }
        }

        /// <summary>For the tests: the standing thing of a kind nearest a place.</summary>
        public KnockThing Nearest(KnockKind kind, Vector3 at, float within)
        {
            KnockThing best = null; float d = within * within;
            foreach (var l in cells.Values) foreach (var t in l) { float q = Flat(t.foot - at); if (t.kind == kind && q < d) { d = q; best = t; } }
            return best;
        }
        public HashSet<KnockThing> All() { var seen = new HashSet<KnockThing>(); foreach (var l in cells.Values) foreach (var t in l) seen.Add(t); return seen; }
        /// <summary>For the tests: a thing that lies, laid somewhere else.</summary>
        public void DropForTest(KnockPiece p, Vector3 at, Quaternion q) { PutForTest(p, at); p.q = p.q0 = q; p.Anew(); lying.Remove(p); moving.Add(p); p.moving = true; p.still = 0f; p.v = Vector3.down * 0.5f; p.start = at; }
        public void PutForTest(KnockPiece p, Vector3 at) { if (!lying.Contains(p)) { moving.Remove(p); lying.Add(p); } p.moving = false; p.v = p.w = Vector3.zero; p.p = p.p0 = at; p.born = Time.time - 5f; p.Show(1f); nextLie = 0f; }
        /// <summary>For the tests: what stood there is down and its triangles are blank in the mesh that is drawn now.</summary>
        public bool Blank(KnockKind kind, Vector3 foot)
        {
            foreach (var s in tiles.Values)
                foreach (var t in kind == KnockKind.Mailbox || kind == KnockKind.Bin ? s.kit : s.signs)
                {
                    if (t.kind != kind || Flat(t.foot - foot) > 0.1f || s.go == null) continue;
                    if (!t.down) return false;
                    if (t.mesh == null) return true;
                    var ix = t.mesh.GetIndices(t.runs[0].sub); int b = t.mesh.GetSubMesh(t.runs[0].sub).indexStart;
                    foreach (var r in t.runs) for (int i = 0; i < r.count; i++) if (ix[r.start - b + i] != 0) return false;
                    return true;
                }
            return false;
        }
        public int CountOf(KnockKind kind) { var seen = new HashSet<KnockThing>(); foreach (var l in cells.Values) foreach (var t in l) if (t.kind == kind) seen.Add(t); return seen.Count; }
    }
}
