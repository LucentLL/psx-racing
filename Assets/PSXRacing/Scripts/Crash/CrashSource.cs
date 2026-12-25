using System;
using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// ONE MODEL'S BODY, MADE READY TO BEND (DAMAGE-1224). Built once per body mesh, the first time a car of that model
    /// is hit, off the main thread, and shared by every car of the model:
    ///   * the points that lie on each other (UV seams, hard edges) know it, so a bent seam stays closed;
    ///   * long triangles are halved until no edge is over <see cref="EdgeM"/>: a door drawn with four triangles has
    ///     nothing to fold. An edge is halved by its own length, so both of its triangles agree and no gap opens;
    ///   * small loose shells (mirrors, exhaust tips, a wing, a lamp) are marked: each moves as one stiff piece.
    /// The rest shape is the authored one to the last vertex: halving a flat triangle changes nothing one can see.
    /// </summary>
    public sealed class CrashSource
    {
        public static float EdgeM = 0.075f;
        /// <summary>The floor pan: nobody sees it fold.</summary>
        const float EdgeFloorM = 0.22f;

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        public struct Vert
        {
            public Vector3 p, n;
            public Vector4 t;
            public Vector2 uv;
            /// <summary>xyz the point's rest place (glass, lamps, snow and drops keep to it), w how scraped it is.</summary>
            public Vector4 rest;
            /// <summary>How hard the metal is folded here, 0..1: a fold is drawn by its facets, not smoothed over.</summary>
            public float crease;
        }

        public string name;
        public Vector3[] pos, nrm;
        public Vector4[] tan;
        public Vector2[] uv;
        public int[] weld, smooth;       // vertex -> its place; vertex -> its place and shading group
        public int[] tris;
        public ushort[] tris16;          // the same as the index buffer wants them (null: over 65,535 points)
        public int[] subStart, subCount;
        public Vector3[] wpos, wnrm, n0; // per place; the resting face normal per shading group
        public float[] even;             // ...and how far its faces agree at rest (1 = flat)
        public int[] wcomp;
        /// <summary>The way the SKIN faces round each place, not the place's own face: the walls of a grille slot or a panel
        /// gap fold with the panel they are cut into, never out through it.</summary>
        public Vector3[] wskin;
        /// <summary>Per loose shell: only the open car has it (the crash bar, the radiator); null: this is the whole car.</summary>
        public bool[] inner;
        Vector3[] grid; float[] gridArea; Vector3Int gridN; Vector3 gridAt;
        const float GridM = 0.09f;
        public float[] calm;             // per place: 1 = in the windows' band, where nothing folds
        public bool[] stiff;             // per loose shell
        public Vector3[] anchor;
        /// <summary>Half the width of a loose shell as wide as the car's glass (wipers, a wing): its two ends go where the body
        /// under each goes, so a squeezed car's wipers do not stand out past its sides. 0: one piece.</summary>
        public float[] wide;
        public Bounds bounds;
        public int VertexCount => pos.Length;
        public int TriangleCount => tris.Length / 3;
        /// <summary>What the preparation took (ms, worker) and what the main thread paid to read the mesh.</summary>
        public double prepMs, readMs;
        public int authoredTris, authoredVerts;
        public volatile bool ready;
        public volatile string failed;
        // the lamp covers' points -> the body place each sits on (worker)
        public Mesh coverRest;
        public Vector3[] coverPos, coverNrm;
        public int[] coverNear;

        static readonly Dictionary<Mesh, CrashSource> made = new Dictionary<Mesh, CrashSource>();

        /// <summary>The source of a body mesh; null when the mesh cannot be read (its importer's Read/Write flag:
        /// the model is not in the prototype). Not <see cref="ready"/> until its worker is done, unless
        /// <paramref name="now"/>.</summary>
        /// <paramref name="whole"/>: the closed body this mesh is a piece of (a panel of its own, the open body): what is
        /// a small loose shell and where the windows are is asked of the whole car.
        public static CrashSource Of(Mesh m, Mesh covers, bool now, Mesh whole = null)
        {
            if (m == null || !m.isReadable) return null;
            if (Application.isMobilePlatform) EdgeM = 0.14f;
            if (made.TryGetValue(m, out var s))
            {
                if (now && !s.ready && s.failed == null)
                {
                    var wait = System.Diagnostics.Stopwatch.StartNew();
                    CrashWorker.Hurry(true);
                    while (!s.ready && s.failed == null) System.Threading.Thread.Sleep(0);
                    CrashWorker.Hurry(false);
                    CrashCost.Wait(wait.Elapsed.TotalMilliseconds);
                }
                return s.failed == null ? s : null;
            }
            var sw = System.Diagnostics.Stopwatch.StartNew();
            s = new CrashSource { name = m.name, pos = m.vertices, nrm = m.normals, tan = m.tangents, uv = m.uv, bounds = whole != null ? whole.bounds : m.bounds };
            int subs = m.subMeshCount;
            var sub = new int[subs][];
            for (int i = 0; i < subs; i++) sub[i] = m.GetTriangles(i);
            if (covers != null && covers.isReadable) { s.coverRest = covers; s.coverPos = covers.vertices; s.coverNrm = covers.normals; }
            s.readMs = sw.Elapsed.TotalMilliseconds;
            made[m] = s;
            if (now) s.Build(sub);
            else CrashWorker.Do(() => s.Build(sub));
            return s.failed == null ? s : null;
        }

        void Build(int[][] sub)
        {
            try
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                Make(sub);
                prepMs = sw.Elapsed.TotalMilliseconds;
                System.Threading.Thread.MemoryBarrier();
                ready = true;
            }
            catch (Exception e)
            {
                failed = e.ToString();
                Debug.LogWarning("[CrashBody] " + name + " cannot bend: " + e.Message);
            }
        }

        static long Key(int a, int b) => a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;

        void Make(int[][] sub)
        {
            int n = pos.Length;
            authoredVerts = n;
            if (nrm == null || nrm.Length != n) nrm = new Vector3[n];
            if (tan == null || tan.Length != n) { tan = new Vector4[n]; for (int i = 0; i < n; i++) tan[i] = new Vector4(1, 0, 0, 1); }
            if (uv == null || uv.Length != n) uv = new Vector2[n];
            // ---- the points that lie on each other
            var P = new List<Vector3>(pos); var N = new List<Vector3>(nrm); var T = new List<Vector4>(tan); var U = new List<Vector2>(uv);
            var W = new List<int>(n); var WP = new List<Vector3>();
            var at = new Dictionary<Vector3Int, int>();
            for (int i = 0; i < n; i++)
            {
                var k = new Vector3Int(Mathf.RoundToInt(pos[i].x * 20000f), Mathf.RoundToInt(pos[i].y * 20000f), Mathf.RoundToInt(pos[i].z * 20000f));
                if (!at.TryGetValue(k, out int w)) { w = WP.Count; at[k] = w; WP.Add(pos[i]); }
                W.Add(w);
            }
            // ---- the loose shells
            var parent = new int[WP.Count];
            for (int i = 0; i < parent.Length; i++) parent[i] = i;
            int Root(int i) { while (parent[i] != i) { parent[i] = parent[parent[i]]; i = parent[i]; } return i; }
            foreach (var s in sub)
                for (int i = 0; i + 2 < s.Length; i += 3)
                {
                    int a = Root(W[s[i]]), b = Root(W[s[i + 1]]), c = Root(W[s[i + 2]]);
                    if (b != a) parent[b] = a;
                    c = Root(c);
                    if (c != a) parent[c] = a;
                }
            var compOf = new Dictionary<int, int>();
            var lo = new List<Vector3>(); var hi = new List<Vector3>(); var mid = new List<Vector3>(); var cnt = new List<int>();
            var WC = new List<int>(WP.Count);
            for (int i = 0; i < WP.Count; i++)
            {
                int r = Root(i);
                if (!compOf.TryGetValue(r, out int c)) { c = lo.Count; compOf[r] = c; lo.Add(WP[i]); hi.Add(WP[i]); mid.Add(Vector3.zero); cnt.Add(0); }
                lo[c] = Vector3.Min(lo[c], WP[i]); hi[c] = Vector3.Max(hi[c], WP[i]); mid[c] += WP[i]; cnt[c]++;
                WC.Add(c);
            }
            // how much of a shell is one sheet that looks up (a pop-up lamp's lid, a hood vent): the sum of its faces against their area
            var looks = new Vector3[lo.Count]; var area = new float[lo.Count]; var lidUp = new float[lo.Count];
            foreach (var s in sub)
                for (int i = 0; i + 2 < s.Length; i += 3)
                {
                    int a = W[s[i]];
                    Vector3 f = Vector3.Cross(WP[W[s[i + 1]]] - WP[a], WP[W[s[i + 2]]] - WP[a]) * 0.5f;
                    looks[WC[a]] += f; area[WC[a]] += f.magnitude; if (f.y > 0f) lidUp[WC[a]] += f.y;
                }
            var beam = new bool[lo.Count]; var lamp = new bool[lo.Count];
            stiff = new bool[lo.Count]; anchor = new Vector3[lo.Count]; wide = new float[lo.Count];
            Vector3 whole = bounds.size;
            for (int c = 0; c < lo.Count; c++)
            {
                Vector3 e = hi[c] - lo[c];
                anchor[c] = mid[c] / Mathf.Max(1, cnt[c]);
                // a mirror, a tip, a lamp; a wing is wide but thin and short; the body itself and a floor pan are neither
                stiff[c] = Mathf.Max(e.y, e.z) < 0.45f && cnt[c] < 3000;
                // a lid lies IN the skin: it bends with the metal round it (as one stiff piece it stood in the air over a sunk nose, 12-25)
                if (stiff[c] && e.x * e.z > 0.03f && e.y < 0.16f && looks[c].y > 0.7f * area[c]) stiff[c] = false;
                // ...and so does a whole pop-up lamp with its lid on top (the bonnet folded and left a black hole over it, 12-25)
                float high = anchor[c].y / Mathf.Max(0.8f, bounds.max.y);
                if (stiff[c] && e.x * e.z > 0.05f && e.y < 0.32f && Mathf.Abs(anchor[c].x) < 0.75f && high > 0.38f && high < 0.66f && lidUp[c] > 0.6f * e.x * e.z) stiff[c] = false;
                // a bumper's bar and the radiator's frame reach across the nose: they bow where they were struck, without a fold
                if (stiff[c] && e.x > 0.5f && high < 0.5f) { stiff[c] = false; beam[c] = true; }
                // a lamp unit as deep as this is shortened with the nose it sits in (in one piece it stood out in front of its own lid)
                if (stiff[c] && e.x > 0.2f && e.z > 0.12f && high < 0.6f) { stiff[c] = false; beam[c] = lamp[c] = true; }
                if (stiff[c] && e.x > 0.45f) { wide[c] = e.x * 0.5f; anchor[c].x = (lo[c].x + hi[c].x) * 0.5f; }
            }
            // ---- long triangles halved
            var subs = new List<int>[sub.Length];
            float floorY = bounds.min.y + 0.10f * whole.y;
            for (int si = 0; si < sub.Length; si++)
            {
                authoredTris += sub[si].Length / 3;
                subs[si] = new List<int>(sub[si]);
            }
            var midV = new Dictionary<long, int>(); var midW = new Dictionary<long, int>();
            bool Long(int va, int vb)
            {
                int wa = W[va], wb = W[vb];
                if (wa == wb || stiff[WC[wa]]) return false;
                Vector3 a = WP[wa], b = WP[wb];
                float lim = (a.y + b.y) * 0.5f < floorY ? EdgeFloorM : beam[WC[wa]] ? 0.17f : EdgeM;
                return (a - b).sqrMagnitude > lim * lim;
            }
            int Mid(int va, int vb)
            {
                long k = Key(va, vb);
                if (midV.TryGetValue(k, out int v)) return v;
                int wa = W[va], wb = W[vb];
                long kw = Key(wa, wb);
                if (!midW.TryGetValue(kw, out int w)) { w = WP.Count; midW[kw] = w; WP.Add((WP[wa] + WP[wb]) * 0.5f); WC.Add(WC[wa]); }
                v = P.Count;
                midV[k] = v;
                P.Add(WP[w]);
                Vector3 nn = N[va] + N[vb];
                N.Add(nn.sqrMagnitude > 1e-10f ? nn.normalized : N[va]);
                Vector4 ta = T[va], tb = T[vb];
                Vector3 tt = (Vector3)ta + (Vector3)tb;
                tt = tt.sqrMagnitude > 1e-10f ? tt.normalized : (Vector3)ta;
                T.Add(new Vector4(tt.x, tt.y, tt.z, ta.w));
                U.Add((U[va] + U[vb]) * 0.5f);
                W.Add(w);
                return v;
            }
            for (int pass = 0; pass < 7; pass++)
            {
                bool any = false;
                midV.Clear(); midW.Clear();
                for (int si = 0; si < subs.Length; si++)
                {
                    var src = subs[si];
                    var dst = new List<int>(src.Count + src.Count / 2);
                    void Tri(int a, int b, int c) { dst.Add(a); dst.Add(b); dst.Add(c); }
                    for (int i = 0; i + 2 < src.Count; i += 3)
                    {
                        int a = src[i], b = src[i + 1], c = src[i + 2];
                        bool ab = Long(a, b), bc = Long(b, c), ca = Long(c, a);
                        int k = (ab ? 1 : 0) + (bc ? 1 : 0) + (ca ? 1 : 0);
                        if (k == 0) { Tri(a, b, c); continue; }
                        any = true;
                        if (k == 3)
                        {
                            int m0 = Mid(a, b), m1 = Mid(b, c), m2 = Mid(c, a);
                            Tri(a, m0, m2); Tri(m0, b, m1); Tri(m2, m1, c); Tri(m0, m1, m2);
                        }
                        else if (k == 1)
                        {
                            if (bc) { int t = a; a = b; b = c; c = t; }
                            else if (ca) { int t = c; c = b; b = a; a = t; }
                            int m = Mid(a, b);
                            Tri(a, m, c); Tri(m, b, c);
                        }
                        else
                        {
                            // turned until a-b is the edge that stays whole
                            if (!bc) { int t = a; a = b; b = c; c = t; }
                            else if (!ca) { int t = c; c = b; b = a; a = t; }
                            int m1 = Mid(b, c), m2 = Mid(c, a);
                            Tri(m1, c, m2);
                            if ((P[a] - P[m1]).sqrMagnitude < (P[b] - P[m2]).sqrMagnitude) { Tri(a, b, m1); Tri(a, m1, m2); }
                            else { Tri(a, b, m2); Tri(b, m1, m2); }
                        }
                    }
                    subs[si] = dst;
                }
                if (!any) break;
            }
            pos = P.ToArray(); nrm = N.ToArray(); tan = T.ToArray(); uv = U.ToArray(); weld = W.ToArray();
            wpos = WP.ToArray(); wcomp = WC.ToArray();
            subStart = new int[subs.Length]; subCount = new int[subs.Length];
            int total = 0;
            for (int i = 0; i < subs.Length; i++) { subStart[i] = total; subCount[i] = subs[i].Count; total += subs[i].Count; }
            tris = new int[total];
            for (int i = 0; i < subs.Length; i++) subs[i].CopyTo(tris, subStart[i]);
            if (pos.Length <= 65535) { tris16 = new ushort[total]; for (int i = 0; i < total; i++) tris16[i] = (ushort)tris[i]; }
            // ---- the shading groups: one place, one authored normal
            smooth = new int[pos.Length];
            var first = new int[wpos.Length]; for (int i = 0; i < first.Length; i++) first[i] = -1;
            var next = new List<int>(); var gn = new List<Vector3>();
            for (int i = 0; i < pos.Length; i++)
            {
                int g = first[weld[i]];
                while (g >= 0 && Vector3.Dot(gn[g], nrm[i]) < 0.9985f) g = next[g];
                if (g < 0) { g = gn.Count; gn.Add(nrm[i]); next.Add(first[weld[i]]); first[weld[i]] = g; }
                smooth[i] = g;
            }
            n0 = new Vector3[gn.Count]; even = new float[gn.Count];
            for (int i = 0; i + 2 < tris.Length; i += 3)
            {
                Vector3 f = Vector3.Cross(pos[tris[i + 1]] - pos[tris[i]], pos[tris[i + 2]] - pos[tris[i]]);
                n0[smooth[tris[i]]] += f; n0[smooth[tris[i + 1]]] += f; n0[smooth[tris[i + 2]]] += f;
                float l = f.magnitude;
                even[smooth[tris[i]]] += l; even[smooth[tris[i + 1]]] += l; even[smooth[tris[i + 2]]] += l;
            }
            for (int i = 0; i < n0.Length; i++) { even[i] = even[i] > 1e-12f ? n0[i].magnitude / even[i] : 1f; n0[i] = n0[i].normalized; }
            // ---- outward, per place
            wnrm = new Vector3[wpos.Length];
            for (int i = 0; i < pos.Length; i++) wnrm[weld[i]] += nrm[i];
            for (int i = 0; i < wnrm.Length; i++) wnrm[i] = stiff[wcomp[i]] || beam[wcomp[i]] ? Vector3.zero : wnrm[i].normalized;
            // ---- THE WINDOWS BREAK, THEY DO NOT FOLD LIKE CLOTH: the band from the belt line to the roof's edge (parts of the
            // car's height over the ground: 0.66 and 0.92 on both measured shells; a pillar in it stays straight too)
            calm = new float[wpos.Length];
            float top = Mathf.Max(0.8f, bounds.max.y);
            for (int i = 0; i < wpos.Length; i++)
            {
                float h = wpos[i].y / top;
                calm[i] = lamp[wcomp[i]] ? 1f : Mathf.Clamp01((h - 0.645f) / 0.03f) * Mathf.Clamp01((0.945f - h) / 0.03f);
            }
            Grid();
            // ---- the lamp covers ride on the glass under them
            if (coverPos != null)
            {
                coverNear = new int[coverPos.Length];
                for (int i = 0; i < coverPos.Length; i++) coverNear[i] = Near(coverPos[i]);
            }
        }

        void Grid()
        {
            gridAt = bounds.min - Vector3.one * GridM;
            Vector3 e = bounds.size / GridM;
            gridN = new Vector3Int(Mathf.CeilToInt(e.x) + 3, Mathf.CeilToInt(e.y) + 3, Mathf.CeilToInt(e.z) + 3);
            var g = new Vector3[gridN.x * gridN.y * gridN.z]; gridArea = new float[g.Length];
            for (int i = 0; i + 2 < tris.Length; i += 3)
            {
                Vector3 a = pos[tris[i]], b = pos[tris[i + 1]], c = pos[tris[i + 2]], f = Vector3.Cross(b - a, c - a);
                int k = Cell((a + b + c) / 3f, out _);
                if (k < 0) continue;
                g[k] += f; gridArea[k] += f.magnitude;
            }
            grid = g;
        }

        int Cell(Vector3 p, out Vector3 t)
        {
            Vector3 q = (p - gridAt) / GridM - Vector3.one * 0.5f;
            int x = Mathf.FloorToInt(q.x), y = Mathf.FloorToInt(q.y), z = Mathf.FloorToInt(q.z);
            t = new Vector3(q.x - x, q.y - y, q.z - z);
            if (x < 0 || y < 0 || z < 0 || x >= gridN.x - 1 || y >= gridN.y - 1 || z >= gridN.z - 1) return -1;
            return x + gridN.x * (y + gridN.y * z);
        }

        /// <summary><see cref="wskin"/> of a source, asked of the whole car (worker; twice gives the same).</summary>
        public void SkinOf(CrashSource s)
        {
            var o = new Vector3[s.wpos.Length];
            for (int i = 0; i < o.Length; i++)
            {
                Vector3 own = s.wnrm[i];
                if (own == Vector3.zero) continue;
                int k = Cell(s.wpos[i], out var t);
                if (k < 0) { o[i] = own; continue; }
                Vector3 a = Vector3.zero; float area = 1e-9f;
                for (int c = 0; c < 8; c++)
                {
                    int j = k + (c & 1) + gridN.x * (((c >> 1) & 1) + gridN.y * (c >> 2));
                    float w = ((c & 1) != 0 ? t.x : 1f - t.x) * ((c & 2) != 0 ? t.y : 1f - t.y) * ((c & 4) != 0 ? t.z : 1f - t.z);
                    a += grid[j] * w; area += gridArea[j] * w;
                }
                o[i] = (a / area + own * 0.22f).normalized;
            }
            if (s != this)
            {
                Vector3Int At(Vector3 p) => new Vector3Int(Mathf.RoundToInt(p.x * 1000f), Mathf.RoundToInt(p.y * 1000f), Mathf.RoundToInt(p.z * 1000f));
                var here = new HashSet<Vector3Int>();
                foreach (var p in wpos) here.Add(At(p));
                var ins = new bool[s.stiff.Length];
                for (int c = 0; c < ins.Length; c++) ins[c] = true;
                for (int i = 0; i < o.Length; i++) if (ins[s.wcomp[i]] && here.Contains(At(s.wpos[i]))) ins[s.wcomp[i]] = false;
                s.inner = ins;
            }
            s.wskin = o;
        }

        /// <summary>The body place nearest a point (rest shape, mesh frame).</summary>
        public int Near(Vector3 p)
        {
            int best = 0; float bd = float.MaxValue;
            for (int i = 0; i < wpos.Length; i++)
            {
                float d = (wpos[i] - p).sqrMagnitude;
                if (d < bd) { bd = d; best = i; }
            }
            return best;
        }
    }

    /// <summary>One car's arithmetic: every blow on the rest shape, into a vertex buffer ready to send. Off the main
    /// thread; the arrays are kept for the car's next hit.</summary>
    public sealed class CrashWork
    {
        public CrashSource src;
        public CrashSource.Vert[] verts;
        public Vector3[] cover, coverN;
        Vector3[] wnew, n1, boxed, boxedSkin;      // (kept: a crash makes no garbage of these)
        float[] wear, area1, line;      // (line: how much a place belongs to a fold line; -1: moved by a blow without lines)
        bool[] moved;
        // the things that sit on the body (plates, lamp glows): rest points in, moves out
        public Vector3[] ridePoint = Array.Empty<Vector3>();
        public int[] rideNear = Array.Empty<int>();
        public Vector3[] rideMove = Array.Empty<Vector3>();
        public Quaternion[] rideTurn = Array.Empty<Quaternion>();
        public double ms;
        public int movedPlaces;
        public float deepest;

        /// <summary>How far a place of the source went in the last run.</summary>
        public Vector3 Move(int place) => wnew != null && src != null && place >= 0 && place < wnew.Length ? wnew[place] - src.wpos[place] : Vector3.zero;

        static Quaternion Turn(Vector3 a, Vector3 b)
        {
            Vector3 v = Vector3.Cross(a, b);
            float w = 1f + Vector3.Dot(a, b);
            if (w < 1e-4f) return Quaternion.identity;
            float l = 1f / Mathf.Sqrt(v.sqrMagnitude + w * w);
            return new Quaternion(v.x * l, v.y * l, v.z * l, w * l);
        }

        /// <summary>The way back (plain arithmetic: this runs off the main thread).</summary>
        static Matrix4x4 Back(Matrix4x4 m)
        {
            Vector3 x = m.GetColumn(0), y = m.GetColumn(1), z = m.GetColumn(2), o = m.GetColumn(3);
            Vector3 a = Vector3.Cross(y, z), b = Vector3.Cross(z, x), c = Vector3.Cross(x, y);
            float det = Vector3.Dot(x, a);
            a /= det; b /= det; c /= det;
            var r = Matrix4x4.identity;
            r.SetRow(0, new Vector4(a.x, a.y, a.z, -Vector3.Dot(a, o)));
            r.SetRow(1, new Vector4(b.x, b.y, b.z, -Vector3.Dot(b, o)));
            r.SetRow(2, new Vector4(c.x, c.y, c.z, -Vector3.Dot(c, o)));
            return r;
        }

        /// <summary>The blows as last worked out, each with the place where it met the skin (CarParts asks how far a mount moved).</summary>
        public DentField[] fields = Array.Empty<DentField>();

        /// <summary>A wheel where the model has it, box frame: hub, tyre radius, half its width.</summary>
        public struct Wheel { public Vector3 c; public float r, half; }
        public Wheel[] wheels = Array.Empty<Wheel>();

        /// <summary>
        /// THE WHEELS STOP THE METAL (coordinator, 12-25: a car crushed from the side had its wheels standing out of the doors).
        /// Tyre, hub and suspension are the hardest thing in a car's side: the skin over a tyre goes in no further than the
        /// tyre's face, the arch round it a little, and a tyre's width and a bit away the door gives as before. What a nose's
        /// crush pushes back into a wheel piles up in front of its tread.
        /// </summary>
        static Vector3 Hold(Wheel[] W, Vector3 x, Vector3 m)
        {
            for (int i = 0; i < W.Length; i++)
            {
                var w = W[i];
                if (x.x * w.c.x <= 0f) continue;
                float s = Mathf.Sign(x.x), cx = Mathf.Abs(w.c.x), inner = cx - w.half, outer = cx + w.half, ax = x.x * s;
                float hold = Mathf.Clamp01((ax - inner + 0.03f) / 0.10f);
                if (hold <= 0f) continue;
                float r0 = Mathf.Sqrt((x.y - w.c.y) * (x.y - w.c.y) + (x.z - w.c.z) * (x.z - w.c.z));
                if (r0 > 2.6f * w.r) continue;
                Vector3 q = x + m;
                float far = Mathf.Clamp01((r0 / w.r - 1.05f) / 1.55f);
                float least = Mathf.Min(ax, outer + 0.012f) - 0.62f * far * far * (3f - 2f * far);
                // (metal draped over a tyre, no edge where it begins to hold)
                const float soft = 0.09f;
                float to = q.x * s, h = Mathf.Clamp01(0.5f + 0.5f * (to - least) / soft);
                float held = Mathf.Min(Mathf.Lerp(least, to, h) + soft * h * (1f - h), Mathf.Max(ax, to));
                q.x = s * Mathf.Lerp(to, held, hold * hold * (3f - 2f * hold));
                float tread = 1.05f * w.r, qy = q.y - w.c.y, qz = q.z - w.c.z, r1 = Mathf.Sqrt(qy * qy + qz * qz);
                if (ax >= inner && q.x * s < outer + 0.08f && r0 >= tread && r1 < tread && r1 > 1e-4f)
                {
                    q.y = w.c.y + qy * (tread / r1);
                    q.z = w.c.z + qz * (tread / r1);
                }
                m = q - x;
            }
            return m;
        }

        /// <param name="whole">The closed body, when <paramref name="s"/> is only a piece of it: a blow starts at the car's
        /// skin, not at the panel's, so both sides of a cut bend alike.</param>
        public void Run(CrashSource s, Matrix4x4 toBox, Dent[] dents, CrashSource whole = null)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            int wc = s.wpos.Length;
            if (src != s || wnew == null)
            {
                src = s;
                wnew = new Vector3[wc]; wear = new float[wc]; moved = new bool[wc]; line = new float[wc];
                n1 = new Vector3[s.n0.Length]; area1 = new float[s.n0.Length];
                verts = new CrashSource.Vert[s.pos.Length];
                rideNear = Array.Empty<int>();
                if (s.coverPos != null) { cover = new Vector3[s.coverPos.Length]; coverN = new Vector3[s.coverPos.Length]; }
            }
            Matrix4x4 back = Back(toBox);
            var F = new DentField[dents.Length];
            for (int k = 0; k < F.Length; k++) F[k] = DentField.Of(dents[k]);
            if (s.wskin == null) (whole ?? s).SkinOf(s);
            // in the box frame once
            if (boxed == null || boxed.Length < wc) boxed = new Vector3[wc];
            var X = boxed;
            for (int i = 0; i < wc; i++) X[i] = toBox.MultiplyPoint3x4(s.wpos[i]);
            // THE SKIN IS WHERE THE CONTACT STARTS: the collision box stands off a rounded nose, the metal does not
            var skin = whole ?? s;
            var XS = X; int xs = wc;
            if (skin != s)
            {
                xs = skin.wpos.Length;
                if (boxedSkin == null || boxedSkin.Length < xs) boxedSkin = new Vector3[xs];
                XS = boxedSkin;
                for (int i = 0; i < xs; i++) XS[i] = toBox.MultiplyPoint3x4(skin.wpos[i]);
            }
            for (int k = 0; k < F.Length; k++)
            {
                float s0 = float.MaxValue, wide = float.MaxValue;
                for (int i = 0; i < xs; i++)
                {
                    if (skin.stiff[skin.wcomp[i]]) continue;
                    float w = F[k].Across(XS[i]);
                    if (w <= 0f) continue;
                    float d = Vector3.Dot(XS[i] - F[k].P, F[k].D);
                    if (w > 0.75f) { if (d < s0) s0 = d; }
                    else if (d < wide) wide = d;
                }
                F[k].s0 = s0 < 1e8f ? s0 : wide < 1e8f ? wide : 0f;
                if (F[k].ends || F[k].roof)
                {
                    // this car's own lid: from its first metal to the foot of the window over it
                    float foot = float.MaxValue, top = -10f;
                    for (int i = 0; i < xs; i++)
                    {
                        if (skin.stiff[skin.wcomp[i]] || Mathf.Abs(XS[i].x) > 0.40f) continue;
                        if (XS[i].y > top) top = XS[i].y;
                        if (F[k].roof || skin.calm[i] < 0.5f || XS[i].z * F[k].D.z > 0f || skin.wnrm[i].y > 0.93f || skin.wnrm[i].y < 0.2f) continue;
                        float d = Vector3.Dot(XS[i] - F[k].P, F[k].D) - F[k].s0;
                        if (d < foot) foot = d;
                    }
                    F[k].Fit(foot < 3f ? foot : F[k].D.z < 0f ? 1.2f : 0.75f, top, top - 0.335f * Mathf.Max(0.8f, skin.bounds.max.y));
                }
            }
            fields = F;
            int places = 0; float deep = 0f;
            var stiffMove = new Vector3[s.stiff.Length]; var stiffEnd = new Vector3[s.stiff.Length];
            for (int c = 0; c < stiffMove.Length; c++)
                if (s.stiff[c])
                {
                    Vector3 Goes(float off)
                    {
                        Vector3 at = toBox.MultiplyPoint3x4(s.anchor[c] + new Vector3(off, 0f, 0f)), m = Vector3.zero; float none = 0f;
                        for (int k = 0; k < F.Length; k++) F[k].Push(at, Vector3.zero, Vector3.zero, s.inner != null && s.inner[c] ? -1f : 1f, ref m, ref none);
                        return m;
                    }
                    stiffMove[c] = Goes(-s.wide[c]);
                    stiffEnd[c] = s.wide[c] > 0f ? Goes(s.wide[c]) : stiffMove[c];
                }
            for (int i = 0; i < wc; i++)
            {
                Vector3 m = Vector3.zero; float w = 0f;
                float hard = 0f;
                int c = s.wcomp[i];
                if (s.stiff[c]) m = s.wide[c] > 0f ? Vector3.Lerp(stiffMove[c], stiffEnd[c], (s.wpos[i].x - s.anchor[c].x) / (2f * s.wide[c]) + 0.5f) : stiffMove[c];
                else
                {
                    Vector3 n = toBox.MultiplyVector(s.wskin[i]).normalized, own = toBox.MultiplyVector(s.wnrm[i]).normalized;
                    float still = s.inner != null && s.inner[c] && n == Vector3.zero ? -1f : s.calm[i];
                    for (int k = 0; k < F.Length; k++)
                    {
                        Vector3 was = m;
                        F[k].Push(X[i], n, own, still, ref m, ref w);
                        if (F[k].ends || F[k].roof) { if (hard >= 0f) hard = Mathf.Max(hard, F[k].line); }
                        else if (m != was) hard = -1f;
                    }
                    if (wheels.Length > 0 && m != Vector3.zero) m = Hold(wheels, X[i], m);
                }
                float len = m.sqrMagnitude;
                wear[i] = w;
                moved[i] = len > 1e-8f; line[i] = hard;
                if (moved[i])
                {
                    wnew[i] = back.MultiplyPoint3x4(X[i] + m);
                    places++;
                    if (len > deep) deep = len;
                }
                else wnew[i] = s.wpos[i];
            }
            movedPlaces = places;
            deepest = Mathf.Sqrt(deep);
            // ---- the faces round the moved places: how far has each shading group turned
            Array.Clear(n1, 0, n1.Length); Array.Clear(area1, 0, area1.Length);
            var T = s.tris; var W = s.weld; var S = s.smooth;
            for (int i = 0; i + 2 < T.Length; i += 3)
            {
                int a = T[i], b = T[i + 1], c = T[i + 2], wa = W[a], wb = W[b], wd = W[c];
                Vector3 pa = wnew[wa];
                Vector3 f = Vector3.Cross(wnew[wb] - pa, wnew[wd] - pa);
                n1[S[a]] += f; n1[S[b]] += f; n1[S[c]] += f;
                float l = f.magnitude;
                area1[S[a]] += l; area1[S[b]] += l; area1[S[c]] += l;
            }
            var V = verts;
            for (int i = 0; i < V.Length; i++)
            {
                int w = W[i];
                V[i].p = wnew[w];
                V[i].uv = s.uv[i];
                V[i].rest = new Vector4(s.pos[i].x, s.pos[i].y, s.pos[i].z, wear[w]);
                Vector3 n = s.nrm[i]; Vector4 t = s.tan[i];
                Vector3 g0 = s.n0[S[i]], g1 = n1[S[i]];
                float l = g1.magnitude, crease = 0f;
                if (l > 1e-12f && g0 != Vector3.zero)
                {
                    g1 /= l;
                    float cs = Vector3.Dot(g0, g1);
                    // (a panel that turned as a whole is flat and bright; hard is where its faces no longer agree: the fold)
                    crease = line[w] >= 0f ? line[w] * Mathf.Clamp01((s.even[S[i]] - l / Mathf.Max(area1[S[i]], 1e-12f) - 0.004f) / 0.030f)
                                           : 0.33f * Mathf.Clamp01((1f - cs - 0.008f) / 0.10f);
                    if (cs < 0.99999f && cs > -0.999f)
                    {
                        Vector3 ax = Vector3.Cross(g0, g1);
                        float k = 1f / (1f + cs);
                        n = (n * cs + Vector3.Cross(ax, n) + ax * (Vector3.Dot(ax, n) * k)).normalized;
                        Vector3 t3 = t;
                        t3 = (t3 * cs + Vector3.Cross(ax, t3) + ax * (Vector3.Dot(ax, t3) * k)).normalized;
                        t = new Vector4(t3.x, t3.y, t3.z, t.w);
                    }
                }
                V[i].n = n; V[i].t = t; V[i].crease = crease;
            }
            if (s.coverPos != null)
                for (int i = 0; i < cover.Length; i++)
                {
                    int w = s.coverNear[i];
                    cover[i] = s.coverPos[i] + (wnew[w] - s.wpos[w]);
                    coverN[i] = s.coverNrm != null && i < s.coverNrm.Length ? s.coverNrm[i] : Vector3.up;
                }
            // ---- what rides on it
            if (rideNear.Length != ridePoint.Length)
            {
                rideNear = new int[ridePoint.Length]; rideMove = new Vector3[ridePoint.Length]; rideTurn = new Quaternion[ridePoint.Length];
                for (int i = 0; i < rideNear.Length; i++) rideNear[i] = s.Near(ridePoint[i]);
            }
            for (int i = 0; i < rideNear.Length; i++)
            {
                int w = rideNear[i];
                rideMove[i] = wnew[w] - s.wpos[w];
                rideTurn[i] = Quaternion.identity;
                if (!moved[w]) continue;
                // the turn of the skin round it: the faces within a hand
                Vector3 a = Vector3.zero, b = Vector3.zero;
                for (int k = 0; k < V.Length; k++)
                    if (((Vector3)V[k].rest - ridePoint[i]).sqrMagnitude < 0.02f && Vector3.Dot(s.nrm[k], s.wnrm[w]) > 0.5f) { a += s.nrm[k]; b += V[k].n; }
                if (a.sqrMagnitude > 1e-6f && b.sqrMagnitude > 1e-6f) rideTurn[i] = Turn(a.normalized, b.normalized);
            }
            ms = sw.Elapsed.TotalMilliseconds;
        }
    }
}
