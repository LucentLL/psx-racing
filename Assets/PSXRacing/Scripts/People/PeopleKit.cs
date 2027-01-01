using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.People
{
    /// <summary>
    /// THE FIGURES of the owner's 100 retro characters (2026-12-30), made ready outside the project: one mesh on 25 flat bones, its loops at 12
    /// frames a second, one 512 px picture. The files are the pack's, so they are not in this repository: tools/people-kit.ps1 lays them into
    /// Resources/People before a build. Without them <see cref="Ready"/> is false and the game is as it was.
    /// </summary>
    public static class PeopleKit
    {
        public const int Stand = 0, Hips = 1, Fold = 2, Talk = 3;
        // (4: seated at a wheel, Drivers.cs) a race's people: the start signal (one time through), cheers, a run, claps, a camcorder at the eye, a flag
        public const int Signal = 5, Cheer = 6, Run = 7, Clap = 8, Film = 9, Wave = 10;
        const uint Magic = 0x314C5050;
        const float PlaceUnit = 1f / 14000f, TurnUnit = 1f / 32767f;

        public sealed class Loop { public int kind, frames; public float fps; public short[] d; }

        public sealed class Figure
        {
            public int id, bones, neck, head, chest, pelvis;
            /// <summary>The bare head's crown, and the top with the hat on, in metres.</summary>
            public float crown, top;
            public Vector3[] at;
            public Mesh mesh;
            /// <summary>The pack's own paint: only read from the build when somebody wears it (the look's row off, or a figure without the new maps).</summary>
            public Texture Sheet => sheet != null ? sheet : id >= Wear.Id ? color : sheet = PeopleKit.Sheet('t', id);
            internal Texture sheet;
            /// <summary>THE LOOK (LAB "peoplelook"): the same mesh with round bodies lit round, and calmer colors with their own relief, roughness and
            /// the shade where cloth always lies near cloth. Null: this figure has none (a kit from before).</summary>
            public Mesh meshNew;
            public Texture color, relief, rough, shade;
            public bool HasLook => meshNew != null && color != null && relief != null && rough != null && shade != null;
            public Loop[] loops;
            readonly Dictionary<int, Mesh> still = new Dictionary<int, Mesh>();
            internal readonly Dictionary<int, Mesh> shades = new Dictionary<int, Mesh>();
            internal Vector3[] v, n, nNew; internal Vector2[] uv; internal BoneWeight[] w; internal int[] tris;

            public int LoopOf(int kind) { for (int i = 0; i < loops.Length; i++) if (loops[i].kind == kind) return i; return -1; }

            /// <summary>The figure at <paramref name="t"/> seconds of a loop: each bone's place and turn, in the figure's own frame.
            /// Between two of the loop's pictures the turns go along a curve through four of them and each bone hangs on the one before it. (To PC152 every bone went
            /// straight from picture to picture: a jolt twelve times a second, and in a quick swing the arms were two inches short on the way.)</summary>
            public void Pose(int loop, float t, Vector3[] p, Quaternion[] q)
            {
                if (PeopleLife.Smooth && bones == Limbs.Count) { Curve(loops[loop], t, p, q); return; }
                var L = loops[loop]; float x = Mathf.Repeat(t * L.fps, L.frames); int a = Mathf.Min((int)x, L.frames - 1), b = (a + 1) % L.frames; float k = x - a;
                int ia = a * bones * 7, ib = b * bones * 7; var d = L.d;
                for (int j = 0; j < bones; j++, ia += 7, ib += 7)
                {
                    p[j] = new Vector3(d[ia] + (d[ib] - d[ia]) * k, d[ia + 1] + (d[ib + 1] - d[ia + 1]) * k, d[ia + 2] + (d[ib + 2] - d[ia + 2]) * k) * PlaceUnit;
                    float ax = d[ia + 3] * TurnUnit, ay = d[ia + 4] * TurnUnit, az = d[ia + 5] * TurnUnit, aw = d[ia + 6] * TurnUnit;
                    float bx = d[ib + 3] * TurnUnit, by = d[ib + 4] * TurnUnit, bz = d[ib + 5] * TurnUnit, bw = d[ib + 6] * TurnUnit;
                    float s = ax * bx + ay * by + az * bz + aw * bw < 0f ? -k : k, r = 1f - k;
                    ax = ax * r + bx * s; ay = ay * r + by * s; az = az * r + bz * s; aw = aw * r + bw * s;
                    float n = 1f / Mathf.Sqrt(ax * ax + ay * ay + az * az + aw * aw);
                    q[j] = new Quaternion(ax * n, ay * n, az * n, aw * n);
                }
            }

            void Curve(Loop L, float t, Vector3[] p, Quaternion[] q)
            {
                int n = L.frames; bool once = L.kind == Signal || L.kind == Drivers.SeatKind; float x = Mathf.Repeat(t * L.fps, n); int a = Mathf.Min((int)x, n - 1), b = once ? Mathf.Min(a + 1, n - 1) : (a + 1) % n; float k = x - a;
                int z = once ? Mathf.Max(a - 1, 0) : (a + n - 1) % n, c = once ? Mathf.Min(a + 2, n - 1) : (a + 2) % n; float k2 = k * k, k3 = k2 * k;
                float w0 = -0.5f * k + k2 - 0.5f * k3, w1 = 1f - 2.5f * k2 + 1.5f * k3, w2 = 0.5f * k + 2f * k2 - 1.5f * k3, w3 = 0.5f * (k3 - k2); int row = bones * 7; int i0 = z * row, i1 = a * row, i2 = b * row, i3 = c * row; var d = L.d;
                for (int j = 0; j < bones; j++, i0 += 7, i1 += 7, i2 += 7, i3 += 7)
                {
                    float ax = d[i1 + 3], ay = d[i1 + 4], az = d[i1 + 5], aw = d[i1 + 6];
                    float s0 = ax * d[i0 + 3] + ay * d[i0 + 4] + az * d[i0 + 5] + aw * d[i0 + 6] < 0f ? -w0 : w0, s2 = ax * d[i2 + 3] + ay * d[i2 + 4] + az * d[i2 + 5] + aw * d[i2 + 6] < 0f ? -w2 : w2, s3 = ax * d[i3 + 3] + ay * d[i3 + 4] + az * d[i3 + 5] + aw * d[i3 + 6] < 0f ? -w3 : w3;
                    ax = ax * w1 + d[i0 + 3] * s0 + d[i2 + 3] * s2 + d[i3 + 3] * s3; ay = ay * w1 + d[i0 + 4] * s0 + d[i2 + 4] * s2 + d[i3 + 4] * s3; az = az * w1 + d[i0 + 5] * s0 + d[i2 + 5] * s2 + d[i3 + 5] * s3; aw = aw * w1 + d[i0 + 6] * s0 + d[i2 + 6] * s2 + d[i3 + 6] * s3;
                    float m = 1f / Mathf.Sqrt(ax * ax + ay * ay + az * az + aw * aw); q[j] = new Quaternion(ax * m, ay * m, az * m, aw * m);
                    int up = Limbs.Parent[j]; if (up > 0) { p[j] = p[up] + q[up] * (at[j] - at[up]); continue; }
                    p[j] = new Vector3(d[i0] * w0 + d[i1] * w1 + d[i2] * w2 + d[i3] * w3, d[i0 + 1] * w0 + d[i1 + 1] * w1 + d[i2 + 1] * w2 + d[i3 + 1] * w3, d[i0 + 2] * w0 + d[i1 + 2] * w1 + d[i2 + 2] * w2 + d[i3 + 2] * w3) * PlaceUnit;
                }
            }

            /// <summary>The same mesh, made once: he goes from one loop to another (RacePeople.cs).</summary>
            public Mesh Shadow(int loop) => still.TryGetValue(loop, out var m) && m != null ? m : Still(loop);
            public bool HasShadow(int loop) => still.TryGetValue(loop, out var m) && m != null;
            /// <summary>The figure standing still in the first moment of a loop: what the sun's map draws (it knows no skinned mesh).</summary>
            public Mesh Still(int loop)
            {
                if (still.TryGetValue(loop, out var m) && m != null && stillOf == loop) return m;
                var p = new Vector3[bones]; var q = new Quaternion[bones]; Pose(loop, 0f, p, q);
                var o = new Vector3[v.Length];
                for (int i = 0; i < v.Length; i++)
                {
                    var bw = w[i];
                    o[i] = (q[bw.boneIndex0] * (v[i] - at[bw.boneIndex0]) + p[bw.boneIndex0]) * bw.weight0
                         + (q[bw.boneIndex1] * (v[i] - at[bw.boneIndex1]) + p[bw.boneIndex1]) * bw.weight1
                         + (q[bw.boneIndex2] * (v[i] - at[bw.boneIndex2]) + p[bw.boneIndex2]) * bw.weight2
                         + (q[bw.boneIndex3] * (v[i] - at[bw.boneIndex3]) + p[bw.boneIndex3]) * bw.weight3;
                }
                stillAt = o; stillOf = loop; if (m != null) return m;
                m = new Mesh { name = "Person " + id + " still", hideFlags = HideFlags.DontSave };
                m.SetVertices(o); m.SetTriangles(tris, 0); m.RecalculateBounds(); m.UploadMeshData(true);
                still[loop] = m; return m;
            }

            /// <summary>Where a sole lies on the floor in a loop's first moment (nobody lifts a foot in these loops): its middle, its way, half its size.</summary>
            public struct Sole { public Vector2 mid, ahead, half; }
            public void Soles(int loop, out Sole left, out Sole right)
            {
                Still(loop); var o = stillAt; var pts = new[] { new List<Vector2>(), new List<Vector2>() }; float midX = 0f; int n = 0;
                foreach (var q in o) if (q.y < 0.05f) { midX += q.x; n++; }
                midX /= Mathf.Max(1, n); foreach (var q in o) if (q.y < 0.05f) pts[q.x < midX ? 0 : 1].Add(new Vector2(q.x, q.z));
                left = One(pts[0]); right = One(pts[1]);
            }
            static Sole One(List<Vector2> l)
            {
                var s = new Sole { ahead = new Vector2(0f, 1f), half = new Vector2(0.05f, 0.14f) }; if (l.Count < 3) return s;
                // the long axis of the points, looking forward
                Vector2 m = Vector2.zero; foreach (var q in l) m += q / l.Count; float xx = 0f, yy = 0f, xy = 0f; foreach (var q in l) { var d = q - m; xx += d.x * d.x; yy += d.y * d.y; xy += d.x * d.y; }
                float a = 0.5f * Mathf.Atan2(2f * xy, xx - yy); s.ahead = new Vector2(Mathf.Cos(a), Mathf.Sin(a)); if (s.ahead.y < 0f) s.ahead = -s.ahead;
                var r = new Vector2(s.ahead.y, -s.ahead.x); float a0 = 9f, a1 = -9f, b0 = 9f, b1 = -9f; foreach (var q in l) { var d = q - m; float u = Vector2.Dot(d, r), w = Vector2.Dot(d, s.ahead); a0 = Mathf.Min(a0, u); a1 = Mathf.Max(a1, u); b0 = Mathf.Min(b0, w); b1 = Mathf.Max(b1, w); }
                s.mid = m + r * ((a0 + a1) * 0.5f) + s.ahead * ((b0 + b1) * 0.5f); s.half = new Vector2((a1 - a0) * 0.5f, (b1 - b0) * 0.5f); return s;
            }
            Vector3[] stillAt; int stillOf = -1;

            internal void Drop() { Bare(); if (id >= Wear.Id) { Wear.Gone(this); return; } foreach (var t in new[] { sheet, color, relief, rough, shade }) if (t != null) Resources.UnloadAsset(t); }
            void Bare() { Drivers.Let(this); Kill(mesh); if (meshNew != mesh) Kill(meshNew); foreach (var m in still.Values) Kill(m); still.Clear(); foreach (var m in shades.Values) Kill(m); shades.Clear(); }

            /// <summary>The made person (Wear.cs) in another shape: whoever shows him is put there anew.</summary>
            internal void Renew(Vector3[] at_, Vector3[] normals, Vector2[] places, BoneWeight[] weights, int[] faces)
            {
                Bare(); stillAt = null; stillOf = -1; v = at_; n = normals; uv = places; w = weights; tris = faces; var bind = new Matrix4x4[bones]; for (int i = 0; i < bones; i++) bind[i] = Matrix4x4.Translate(-at[i]);
                var m = new Mesh { name = "Person " + id, hideFlags = HideFlags.DontSave }; m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(tris, 0); m.boneWeights = w; m.bindposes = bind; m.RecalculateBounds(); m.UploadMeshData(true); mesh = meshNew = m;
            }
            static void Kill(Object o) { if (o == null) return; if (Application.isPlaying) Object.Destroy(o); else Object.DestroyImmediate(o); }
        }

        static readonly Dictionary<int, Figure> have = new Dictionary<int, Figure>();
        static int ready;   // 0 not looked, 1 there, 2 not there
        static bool wear;
        /// <summary>The kit has the wardrobe too (Wear.cs).</summary>
        internal static bool HasWear => Ready && wear;
        internal static void Give(int id, Figure f) => have[id] = f;

        /// <summary>The kit was staged into this build.</summary>
        public static bool Ready
        {
            get
            {
                if (ready == 0) { var t = Resources.Load<TextAsset>("People/kit"); ready = t != null ? 1 : 2; if (t != null) { wear = t.text.Contains("wearmoves.bytes "); Resources.UnloadAsset(t); } }
                return ready == 1;
            }
        }

        public static Figure Load(int id)
        {
            Figure f; if (id == Wear.Id) { Wear.Come(true); have.TryGetValue(id, out f); return f; }
            if (have.TryGetValue(id, out f)) return f;
            var t = Ready ? Resources.Load<TextAsset>("People/p" + id.ToString("000")) : null;
            if (t != null)
            {
                try { f = Meshes(Unpack(t.bytes)); if (f.meshNew != null) { f.color = Sheet('c', id); f.relief = Sheet('n', id); f.rough = Sheet('r', id); f.shade = Sheet('o', id); } }
                catch (System.Exception e) { Debug.LogWarning("People: figure " + id + " cannot be read (" + e.Message + ")"); f = null; }
                Resources.UnloadAsset(t);
            }
            have[id] = f; return f;
        }

        static Texture2D Sheet(char what, int id) => Resources.Load<Texture2D>("People/" + what + id.ToString("000"));

        /// <summary>Meshes and pictures of figures nobody wears any more (a new scene).</summary>
        public static void Clear() { foreach (var f in have.Values) f?.Drop(); have.Clear(); }

        /// <summary>One figure nobody wears any more.</summary>
        internal static void Free(int id) { if (have.TryGetValue(id, out var f)) { f?.Drop(); have.Remove(id); } }

        /// <summary>The bytes as numbers: no Unity object in here, so a worker can do it.</summary>
        static Figure Unpack(byte[] raw)
        {
            using (var r = new System.IO.BinaryReader(new System.IO.MemoryStream(raw)))
            {
                if (r.ReadUInt32() != Magic) throw new System.Exception("not a figure");
                var f = new Figure { id = r.ReadInt32(), crown = r.ReadSingle(), top = r.ReadSingle() }; r.ReadSingle();
                f.bones = r.ReadInt32(); int nv = r.ReadInt32(), ni = r.ReadInt32(), nl = r.ReadInt32(); r.ReadInt32();
                f.neck = r.ReadInt32(); f.head = r.ReadInt32(); f.chest = r.ReadInt32(); f.pelvis = r.ReadInt32();
                f.at = new Vector3[f.bones]; for (int i = 0; i < f.bones; i++) f.at[i] = V3(r);
                var v = new Vector3[nv]; var n = new Vector3[nv]; var uv = new Vector2[nv]; var w = new BoneWeight[nv];
                for (int i = 0; i < nv; i++)
                {
                    v[i] = V3(r); n[i] = V3(r); uv[i] = new Vector2(r.ReadSingle(), r.ReadSingle());
                    w[i].boneIndex0 = r.ReadByte(); w[i].boneIndex1 = r.ReadByte(); w[i].boneIndex2 = r.ReadByte(); w[i].boneIndex3 = r.ReadByte();
                    w[i].weight0 = r.ReadByte() / 255f; w[i].weight1 = r.ReadByte() / 255f; w[i].weight2 = r.ReadByte() / 255f; w[i].weight3 = r.ReadByte() / 255f;
                }
                var idx = new int[ni]; for (int i = 0; i < ni; i++) idx[i] = r.ReadUInt16();
                f.loops = new Loop[nl];
                for (int k = 0; k < nl; k++)
                {
                    var L = new Loop { kind = r.ReadInt32(), frames = r.ReadInt32(), fps = r.ReadInt32() }; r.ReadInt32();
                    L.d = new short[L.frames * f.bones * 7]; for (int i = 0; i < L.d.Length; i++) L.d[i] = r.ReadInt16();
                    f.loops[k] = L;
                }
                f.v = v; f.w = w; f.tris = idx; f.n = n; f.uv = uv;
                if (r.BaseStream.Position < r.BaseStream.Length && r.ReadInt32() == 1) { f.nNew = new Vector3[nv]; for (int i = 0; i < nv; i++) f.nNew[i] = new Vector3(r.ReadInt16(), r.ReadInt16(), r.ReadInt16()).normalized; }
                return f;
            }
        }

        static Figure Meshes(Figure f)
        {
            var m = new Mesh { name = "Person " + f.id, hideFlags = HideFlags.DontSave };
            m.SetVertices(f.v); m.SetNormals(f.n); m.SetUVs(0, f.uv); m.SetTriangles(f.tris, 0); m.boneWeights = f.w;
            var bind = new Matrix4x4[f.bones]; for (int i = 0; i < f.bones; i++) bind[i] = Matrix4x4.Translate(-f.at[i]);
            m.bindposes = bind; m.RecalculateBounds();
            if (f.nNew != null) { var x = Object.Instantiate(m); x.name = m.name + " look"; x.hideFlags = HideFlags.DontSave; x.SetNormals(f.nNew); x.UploadMeshData(true); f.meshNew = x; }
            m.UploadMeshData(true); f.mesh = m; f.n = f.nNew != null ? f.nNew : f.n; f.nNew = null; return f;   // (skin, uv and normals stay: Drivers.cs makes one mesh of him, the seats and the wheel)
        }

        /// <summary>
        /// A figure on his way: his bytes and maps come while the game goes on, a worker unpacks them, and only the meshes are left for the main thread
        /// (NEW GAME's page fetches the ones beside him). <see cref="Step"/> once a frame until it says true; then Load has him at once.
        /// </summary>
        public sealed class Coming
        {
            public readonly int id;
            readonly string three, which; readonly ResourceRequest raw; readonly ResourceRequest[] maps; System.Threading.Tasks.Task<Figure> work; bool over;
            static readonly List<int> asked = new List<int>();
            public Coming(int figure)
            {
                id = figure; asked.Add(id); three = id.ToString("000"); which = "cnro"; if (id == Wear.Id) return;   // (the page wears the new look; the pack's paint is read when somebody in the crowd wears it)
                raw = Resources.LoadAsync<TextAsset>("People/p" + three);
                maps = new ResourceRequest[which.Length];
            }

            bool End() { if (!over) { over = true; asked.Remove(id); } return true; }

            /// <summary>True: he is here (or there is no such figure). His maps come one after the other, so that no frame has them all to take in; in a
            /// <paramref name="hurry"/> (the player waits for him) all at once.</summary>
            public bool Step(bool hurry)
            {
                if (id == Wear.Id) return over || Wear.Come() && End();
                if (over || have.ContainsKey(id)) return End();
                for (int i = 0; i < maps.Length; i++) { if (maps[i] == null) maps[i] = Resources.LoadAsync<Texture2D>("People/" + which[i] + three); if (!hurry && !maps[i].isDone) break; }
                if (work == null)
                {
                    if (!raw.isDone) return false; var t = raw.asset as TextAsset; if (t == null) { have[id] = null; return End(); }
                    var bytes = t.bytes; Resources.UnloadAsset(t);
#if UNITY_WEBGL && !UNITY_EDITOR
                    work = System.Threading.Tasks.Task.FromResult(Unpack(bytes));
#else
                    work = System.Threading.Tasks.Task.Run(() => Unpack(bytes));
#endif
                    return false;
                }
                if (!work.IsCompleted) return false; foreach (var m in maps) if (m == null || !m.isDone) return false;
                if (work.IsFaulted) { Debug.LogWarning("People: figure " + id + " cannot be read (" + work.Exception.GetBaseException().Message + ")"); have[id] = null; return End(); }
                var f = Meshes(work.Result); f.color = maps[0].asset as Texture2D; f.relief = maps[1].asset as Texture2D; f.rough = maps[2].asset as Texture2D; f.shade = maps[3].asset as Texture2D; if (maps.Length > 4) f.sheet = maps[4].asset as Texture2D;
                have[id] = f; return End();
            }

            /// <summary>The page has gone: what still arrives is let go (unless the page is up again and waits for the same one).</summary>
            public void Leave()
            {
                if (over) return; End(); int who = id; if (id == Wear.Id) return;
                void Free(ResourceRequest m) => m.completed += _ => { if (m.asset != null && !have.ContainsKey(who) && !asked.Contains(who)) Resources.UnloadAsset(m.asset); };
                if (work == null) Free(raw); foreach (var m in maps) if (m != null) Free(m);
            }
        }

        /// <summary>He is loaded: Load costs nothing.</summary>
        public static bool Has(int id) => have.ContainsKey(id) && (id != Wear.Id || Wear.Dressed);

        static Vector3 V3(System.IO.BinaryReader r) => new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
    }
}
