using System;
using System.Threading;
using Unity.Burst;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// THE CRASH'S INNER LOOPS, COMPILED (12-29, coordinator: the bent shape was there 0.27 to 0.52 s after the hit, the car had stopped by then).
    /// The game runs on Mono, and the pull, the light and the maps of the skin are plain loops over arrays: four fifths of a hit's time.
    /// Here they are as Burst compiles them, called from the crash worker through function pointers. The same loops in the same order, so the same
    /// shape; where Burst is not there (or with PSX_CRASH_FAST=0) the very same methods run as ordinary code.
    /// An assembly of its own only because of the pointers: the game's own code stays without them.
    /// </summary>
    [BurstCompile(CompileSynchronously = true)]
    public static unsafe class CrashFast
    {
        delegate void Kernel(IntPtr args);
        static Kernel[] fast; static int tried;
        public static bool On = Environment.GetEnvironmentVariable("PSX_CRASH_FAST") != "0";
        /// <summary>The compiled loops are in use.</summary>
        public static bool Compiled => On && Volatile.Read(ref fast) != null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Early() => Ready();

        /// <summary>Main thread, once, before the first hit.</summary>
        public static void Ready()
        {
            if (!On || Interlocked.Exchange(ref tried, 1) != 0) return;
            try
            {
                var k = new Kernel[]
                {
                    BurstCompiler.CompileFunctionPointer<Kernel>(LinesK).Invoke, BurstCompiler.CompileFunctionPointer<Kernel>(FlatsK).Invoke,
                    BurstCompiler.CompileFunctionPointer<Kernel>(CalmK).Invoke, BurstCompiler.CompileFunctionPointer<Kernel>(TurnsK).Invoke,
                    BurstCompiler.CompileFunctionPointer<Kernel>(SettleK).Invoke, BurstCompiler.CompileFunctionPointer<Kernel>(SkinK).Invoke,
                    BurstCompiler.CompileFunctionPointer<Kernel>(ReachK).Invoke, BurstCompiler.CompileFunctionPointer<Kernel>(FacesK).Invoke,
                    BurstCompiler.CompileFunctionPointer<Kernel>(AgreeK).Invoke, BurstCompiler.CompileFunctionPointer<Kernel>(StandK).Invoke,
                    BurstCompiler.CompileFunctionPointer<Kernel>(ShareK).Invoke, BurstCompiler.CompileFunctionPointer<Kernel>(TurnedK).Invoke,
                    BurstCompiler.CompileFunctionPointer<Kernel>(NearK).Invoke,
                };
                Volatile.Write(ref fast, k);
            }
            catch (Exception e) { Debug.LogWarning("[CrashFast] the plain loops it is: " + e.Message); }
        }

        static void Do(int k, void* a)
        {
            var f = On ? Volatile.Read(ref fast) : null;
            if (f != null) { f[k]((IntPtr)a); return; }
            var p = (IntPtr)a;
            switch (k)
            {
                case 0: LinesK(p); break; case 1: FlatsK(p); break; case 2: CalmK(p); break; case 3: TurnsK(p); break; case 4: SettleK(p); break;
                case 5: SkinK(p); break; case 6: ReachK(p); break; case 7: FacesK(p); break; case 8: AgreeK(p); break; case 9: StandK(p); break;
                case 10: ShareK(p); break; case 11: TurnedK(p); break; case 12: NearK(p); break;
            }
        }

        // =====================================================================
        //  The pull (CrashPull)
        // =====================================================================
        struct LinesA { public int* A, B, pick; public Vector3* V, u; public float* L, w; public int m, back; public float over, worst; }

        /// <summary>One pass over the lines: each that is longer than it may be pulls its ends together. The longest is given back.</summary>
        public static float Lines(int[] A, int[] B, Vector3[] V, float[] L, Vector3[] u, float[] w, int[] pick, int m, bool back, float over)
        {
            if (m <= 0) return 1f;
            fixed (int* a = A, b = B, p = pick) fixed (Vector3* v = V, x = u) fixed (float* l = L, g = w)
            {
                var k = new LinesA { A = a, B = b, pick = p, V = v, u = x, L = l, w = g, m = m, back = back ? 1 : 0, over = over };
                Do(0, &k); return k.worst;
            }
        }
        [BurstCompile(CompileSynchronously = true, DisableDirectCall = true), AOT.MonoPInvokeCallback(typeof(Kernel))]
        static void LinesK(IntPtr args)
        {
            var k = (LinesA*)args; var u = k->u; var w = k->w; float worst = 1f; int m = k->m; bool back = k->back != 0;
            for (int q = 0; q < m; q++)
            {
                int e = back ? m - 1 - q : q; if (k->pick != null) e = k->pick[e];
                int a = k->A[e], b = k->B[e]; float l = k->L[e];
                float dx = k->V[e].x + u[b].x - u[a].x, dy = k->V[e].y + u[b].y - u[a].y, dz = k->V[e].z + u[b].z - u[a].z, d2 = dx * dx + dy * dy + dz * dz;
                if (d2 <= l * l) continue;
                float d = Mathf.Sqrt(d2), wa = w[a], wb = w[b]; if (wa + wb <= 0f) continue;
                float f = k->over * (d - l) / (d * (wa + wb));
                if (d > worst * l && l > 0.01f) worst = d / l;
                float ka = f * wa, kb = f * wb;
                u[a].x += dx * ka; u[a].y += dy * ka; u[a].z += dz * ka;
                u[b].x -= dx * kb; u[b].y -= dy * kb; u[b].z -= dz * kb;
            }
            k->worst = worst;
        }

        struct FlatsA { public int* fa, fb, fc, flat; public Vector3* fway, u; public float* fmost, ft, w; public int n, back; public float over; }

        /// <summary>The same from a corner to the side across it.</summary>
        public static void Flats(int[] fa, int[] fb, int[] fc, Vector3[] fway, float[] fmost, float[] ft, Vector3[] u, float[] w, int[] flat, int n, bool back, float over)
        {
            if (n <= 0) return;
            fixed (int* a = fa, b = fb, c = fc, p = flat) fixed (Vector3* v = fway, x = u) fixed (float* l = fmost, t = ft, g = w)
            {
                var k = new FlatsA { fa = a, fb = b, fc = c, flat = p, fway = v, u = x, fmost = l, ft = t, w = g, n = n, back = back ? 1 : 0, over = over };
                Do(1, &k);
            }
        }
        [BurstCompile(CompileSynchronously = true, DisableDirectCall = true), AOT.MonoPInvokeCallback(typeof(Kernel))]
        static void FlatsK(IntPtr args)
        {
            var k = (FlatsA*)args; var u = k->u; var w = k->w; int n = k->n; bool back = k->back != 0;
            for (int q = 0; q < n; q++)
            {
                int e = k->flat[back ? n - 1 - q : q], a = k->fa[e], b = k->fb[e], c = k->fc[e]; float l = k->fmost[e], f1 = k->ft[e], f0 = 1f - f1;
                float dx = k->fway[e].x + u[b].x * f0 + u[c].x * f1 - u[a].x, dy = k->fway[e].y + u[b].y * f0 + u[c].y * f1 - u[a].y, dz = k->fway[e].z + u[b].z * f0 + u[c].z * f1 - u[a].z, d2 = dx * dx + dy * dy + dz * dz;
                if (d2 <= l * l) continue;
                float d = Mathf.Sqrt(d2), wa = w[a], wb = w[b], wc = w[c], all = wa + wb * f0 * f0 + wc * f1 * f1; if (all <= 0f) continue;
                float f = k->over * (d - l) / (d * all), ka = f * wa, kb = f * wb * f0, kc = f * wc * f1;
                u[a].x += dx * ka; u[a].y += dy * ka; u[a].z += dz * ka;
                u[b].x -= dx * kb; u[b].y -= dy * kb; u[b].z -= dz * kb;
                u[c].x -= dx * kc; u[c].y -= dy * kc; u[c].z -= dz * kc;
            }
        }

        struct CalmA { public int* act, a, b; public float* most, mass, give, beside; public Vector3* U, U0, M; public int lines, n; }

        /// <summary>The pull evened out over the neighbours (CrashPull.Calm).</summary>
        public static void Calm(int[] act, int lines, int[] a, int[] b, float[] most, Vector3[] U, Vector3[] U0, Vector3[] M, float[] mass, float[] give, float[] beside, int n)
        {
            fixed (int* p = act, pa = a, pb = b) fixed (float* l = most, m = mass, g = give, s = beside) fixed (Vector3* u = U, u0 = U0, mm = M)
            {
                var k = new CalmA { act = p, a = pa, b = pb, most = l, mass = m, give = g, beside = s, U = u, U0 = u0, M = mm, lines = lines, n = n };
                Do(2, &k);
            }
        }
        [BurstCompile(CompileSynchronously = true, DisableDirectCall = true), AOT.MonoPInvokeCallback(typeof(Kernel))]
        static void CalmK(IntPtr args)
        {
            var k = (CalmA*)args; var U = k->U; var U0 = k->U0; var M = k->M; var mass = k->mass;
            for (int turn = 0; turn < 8; turn++)
            {
                for (int i = 0; i < k->n; i++) { M[i].x = M[i].y = M[i].z = 0f; mass[i] = 0f; }
                bool all = turn < 5;
                for (int q = 0; q < k->lines; q++)
                {
                    int e = k->act[q], a = k->a[e], b = k->b[e]; float w = 1f / (0.004f + k->most[e]);
                    M[a] += U[b] * w; mass[a] += w; M[b] += U[a] * w; mass[b] += w;
                    if (all) { M[a] -= U0[b] * w; M[b] -= U0[a] * w; }
                }
                for (int i = 0; i < k->n; i++)
                {
                    if (mass[i] <= 0f || k->give[i] == 0.2f) continue;
                    float s = k->beside[i];
                    if (all) { U[i] += 0.5f * (U0[i] + M[i] / mass[i] - U[i]); continue; }
                    if (s > 0f) U[i] += 0.6f * Mathf.Min(1f, 1.5f * s) * (M[i] / mass[i] - U[i]);
                }
            }
        }

        struct TurnsA { public int* act, a, b, count; public Vector3* way, U, T0, T1, T2; public float* mass; public int lines; }

        /// <summary>What the lines round each node did, summed (CrashPull.Turns).</summary>
        public static void Turns(int[] act, int lines, int[] a, int[] b, int[] count, Vector3[] way, Vector3[] U, Vector3[] T0, Vector3[] T1, Vector3[] T2, float[] mass)
        {
            fixed (int* p = act, pa = a, pb = b, c = count) fixed (Vector3* w = way, u = U, t0 = T0, t1 = T1, t2 = T2) fixed (float* m = mass)
            {
                var k = new TurnsA { act = p, a = pa, b = pb, count = c, way = w, U = u, T0 = t0, T1 = t1, T2 = t2, mass = m, lines = lines };
                Do(3, &k);
            }
        }
        [BurstCompile(CompileSynchronously = true, DisableDirectCall = true), AOT.MonoPInvokeCallback(typeof(Kernel))]
        static void TurnsK(IntPtr args)
        {
            var k = (TurnsA*)args; var U = k->U; var mass = k->mass;
            for (int q = 0; q < k->lines; q++)
            {
                int e = k->act[q], a = k->a[e], b = k->b[e]; if (k->count[a] < 2 && k->count[b] < 2) continue;
                Vector3 r = k->way[e], p = r + U[b] - U[a]; float l2 = r.sqrMagnitude, w = 1f / (0.004f + Mathf.Sqrt(l2)); p *= w;
                Vector3 px = p * r.x, py = p * r.y, pz = p * r.z; l2 *= w;
                k->T0[a] += px; k->T1[a] += py; k->T2[a] += pz; mass[a] += l2; k->T0[b] += px; k->T1[b] += py; k->T2[b] += pz; mass[b] += l2;
            }
        }

        struct SettleA { public int* pact, qact, pa, pb, qa, qb, qc, unit; public float* pmost, qmost, qt; public Vector3* x; public bool* moved; public int m, n, rounds; }

        /// <summary>The last strokes, point by point (CrashPull.Settle).</summary>
        public static void Settle(int[] pact, int m, int[] qact, int n, int[] pa, int[] pb, float[] pmost, int[] qa, int[] qb, int[] qc, float[] qmost, float[] qt, int[] unit, Vector3[] x, bool[] moved, int rounds)
        {
            fixed (int* p = pact, q = qact, a = pa, b = pb, c = qa, d = qb, e = qc, u = unit) fixed (float* l = pmost, l2 = qmost, t = qt) fixed (Vector3* v = x) fixed (bool* mv = moved)
            {
                var k = new SettleA { pact = p, qact = q, pa = a, pb = b, qa = c, qb = d, qc = e, unit = u, pmost = l, qmost = l2, qt = t, x = v, moved = mv, m = m, n = n, rounds = rounds };
                Do(4, &k);
            }
        }
        [BurstCompile(CompileSynchronously = true, DisableDirectCall = true), AOT.MonoPInvokeCallback(typeof(Kernel))]
        static void SettleK(IntPtr args)
        {
            var k = (SettleA*)args; var x = k->x; var moved = k->moved; var U1 = k->unit; int m = k->m, n = k->n;
            for (int pass = 0; pass < k->rounds; pass++)
            {
                bool back = (pass & 1) == 1; int bad = 0;
                for (int q = 0; q < m; q++)
                {
                    int e = k->pact[back ? m - 1 - q : q], a = k->pa[e], b = k->pb[e]; float l = k->pmost[e], dx = x[b].x - x[a].x, dy = x[b].y - x[a].y, dz = x[b].z - x[a].z, d2 = dx * dx + dy * dy + dz * dz;
                    if (d2 <= l * l) continue;
                    float d = Mathf.Sqrt(d2), wa = U1[a] >= 0 ? 0f : 1f, wb = U1[b] >= 0 ? 0f : 1f; if (wa + wb <= 0f) continue;
                    if (d > 1.02f * l) bad++;
                    float f = 1.1f * (d - l) / (d * (wa + wb)), ka = f * wa, kb = f * wb;
                    x[a].x += dx * ka; x[a].y += dy * ka; x[a].z += dz * ka; x[b].x -= dx * kb; x[b].y -= dy * kb; x[b].z -= dz * kb;
                    if (wa > 0f) moved[a] = true; if (wb > 0f) moved[b] = true;
                }
                for (int q = 0; q < n; q++)
                {
                    int e = k->qact[back ? n - 1 - q : q], a = k->qa[e], b = k->qb[e], c = k->qc[e]; float l = k->qmost[e], f1 = k->qt[e], f0 = 1f - f1;
                    float dx = x[b].x * f0 + x[c].x * f1 - x[a].x, dy = x[b].y * f0 + x[c].y * f1 - x[a].y, dz = x[b].z * f0 + x[c].z * f1 - x[a].z, d2 = dx * dx + dy * dy + dz * dz;
                    if (d2 <= l * l) continue;
                    float d = Mathf.Sqrt(d2), wa = U1[a] >= 0 ? 0f : 1f, wb = U1[b] >= 0 ? 0f : 1f, wc = U1[c] >= 0 ? 0f : 1f, all = wa + wb * f0 * f0 + wc * f1 * f1; if (all <= 0f) continue;
                    if (d > 1.02f * l) bad++;
                    float f = 1.1f * (d - l) / (d * all), ka = f * wa, kb = f * wb * f0, kc = f * wc * f1;
                    x[a].x += dx * ka; x[a].y += dy * ka; x[a].z += dz * ka; x[b].x -= dx * kb; x[b].y -= dy * kb; x[b].z -= dz * kb; x[c].x -= dx * kc; x[c].y -= dy * kc; x[c].z -= dz * kc;
                    if (wa > 0f) moved[a] = true; if (wb > 0f) moved[b] = true; if (wc > 0f) moved[c] = true;
                }
                if (bad == 0) break;
            }
        }

        // =====================================================================
        //  The skin from ahead or behind (CrashWork.Behind)
        // =====================================================================
        struct SkinA { public int* tri, T, W; public byte* cut; public Vector3* x; public bool* moved; public float* now; public int n, nx, ny, any; public float S, G; }

        /// <summary>The bent skin's map: the nearest of it in every square. True: some of it has moved.</summary>
        public static bool Skin(int[] tri, byte[] cut, int[] T, int[] W, Vector3[] x, bool[] moved, float[] now, int nx, int ny, float S, float G)
        {
            fixed (int* t = tri, tt = T, w = W) fixed (byte* c = cut) fixed (Vector3* v = x) fixed (bool* m = moved) fixed (float* o = now)
            {
                var k = new SkinA { tri = t, T = tt, W = w, cut = c, x = v, moved = m, now = o, n = tri.Length, nx = nx, ny = ny, S = S, G = G };
                Do(5, &k); return k.any != 0;
            }
        }
        [BurstCompile(CompileSynchronously = true, DisableDirectCall = true), AOT.MonoPInvokeCallback(typeof(Kernel))]
        static void SkinK(IntPtr args)
        {
            var k = (SkinA*)args; var now = k->now; float S = k->S, G = k->G; int nx = k->nx, ny = k->ny;
            for (int j = 0; j < k->n; j++)
            {
                int i = k->tri[j], a = k->W[k->T[i]], b = k->W[k->T[i + 1]], c = k->W[k->T[i + 2]], n = k->cut[j];
                Vector3 qa = k->x[a], qb = k->x[b], qc = k->x[c]; if (k->moved[a]) k->any = 1;
                float bx = qb.x - qa.x, by = qb.y - qa.y, bz = qb.z - qa.z, cx = qc.x - qa.x, cy = qc.y - qa.y, cz = qc.z - qa.z;
                for (int u = 0; u <= n; u++)
                {
                    float fu = (float)u / n;
                    for (int v = 0; v <= n - u; v++)
                    {
                        float fv = (float)v / n, z = S * (qa.z + bz * fu + cz * fv);
                        int p = Mathf.FloorToInt((qa.x + bx * fu + cx * fv) / G + nx * 0.5f), q = Mathf.FloorToInt((qa.y + by * fu + cy * fv) / G);
                        if (p < 0 || q < 0 || p >= nx || q >= ny) continue;
                        int at = p + nx * q; if (z < now[at]) now[at] = z;
                    }
                }
            }
        }

        // =====================================================================
        //  The light (CrashWork.Touched, Lone, Flat, Even)
        // =====================================================================
        struct ReachA { public int* T, W, S, hitTri, hitVert, list; public bool* moved, inHit, listed; public int nT, nV, all, tris, verts, groups; }

        /// <summary>What the hit reached: the vertices that moved, the smoothing groups at the triangles that touch them, and every triangle at one of those.</summary>
        public static void Reach(int[] T, int[] W, int[] S, bool[] moved, bool all, bool[] inHit, bool[] listed, int[] hitTri, int[] hitVert, int[] list, out int tris, out int verts, out int groups)
        {
            fixed (int* t = T, w = W, s = S, ht = hitTri, hv = hitVert, l = list) fixed (bool* m = moved, h = inHit, d = listed)
            {
                var k = new ReachA { T = t, W = w, S = s, hitTri = ht, hitVert = hv, list = l, moved = m, inHit = h, listed = d, nT = T.Length, nV = W.Length, all = all ? 1 : 0 };
                Do(6, &k); tris = k.tris; verts = k.verts; groups = k.groups;
            }
        }
        [BurstCompile(CompileSynchronously = true, DisableDirectCall = true), AOT.MonoPInvokeCallback(typeof(Kernel))]
        static void ReachK(IntPtr args)
        {
            var k = (ReachA*)args; var T = k->T; var W = k->W; var S = k->S; int tris = 0, verts = 0, groups = 0;
            for (int i = 0; i < k->nV; i++) if (k->moved[W[i]]) { k->hitVert[verts++] = i; k->inHit[S[i]] = true; }
            for (int i = 0; i + 2 < k->nT; i += 3)
                if (k->all != 0 || k->moved[W[T[i]]] || k->moved[W[T[i + 1]]] || k->moved[W[T[i + 2]]]) { k->inHit[S[T[i]]] = true; k->inHit[S[T[i + 1]]] = true; k->inHit[S[T[i + 2]]] = true; }
            for (int i = 0; i + 2 < k->nT; i += 3)
            {
                int a = S[T[i]], b = S[T[i + 1]], c = S[T[i + 2]];
                if (!k->inHit[a] && !k->inHit[b] && !k->inHit[c]) continue;
                k->hitTri[tris++] = i;
                if (!k->listed[a]) { k->listed[a] = true; k->list[groups++] = a; }
                if (!k->listed[b]) { k->listed[b] = true; k->list[groups++] = b; }
                if (!k->listed[c]) { k->listed[c] = true; k->list[groups++] = c; }
            }
            k->tris = tris; k->verts = verts; k->groups = groups;
        }

        struct FacesA { public int* T, W, S, hitTri; public Vector3* x, n1; public float* area; public bool* inHit; public int tris; }

        /// <summary>The faces round each group the hit reached: their sum and their area.</summary>
        public static void Faces(int[] T, int[] W, int[] S, int[] hitTri, int tris, Vector3[] x, Vector3[] n1, float[] area, bool[] inHit)
        {
            fixed (int* t = T, w = W, s = S, h = hitTri) fixed (Vector3* v = x, n = n1) fixed (float* a = area) fixed (bool* i = inHit)
            {
                var k = new FacesA { T = t, W = w, S = s, hitTri = h, x = v, n1 = n, area = a, inHit = i, tris = tris };
                Do(7, &k);
            }
        }
        [BurstCompile(CompileSynchronously = true, DisableDirectCall = true), AOT.MonoPInvokeCallback(typeof(Kernel))]
        static void FacesK(IntPtr args)
        {
            var k = (FacesA*)args; var T = k->T; var W = k->W; var S = k->S;
            for (int q = 0; q < k->tris; q++)
            {
                int i = k->hitTri[q], a = T[i], b = T[i + 1], c = T[i + 2], sa = S[a], sb = S[b], sc = S[c];
                Vector3 pa = k->x[W[a]], f = Vector3.Cross(k->x[W[b]] - pa, k->x[W[c]] - pa);
                float l = f.magnitude;
                if (k->inHit[sa]) { k->n1[sa] += f; k->area[sa] += l; } if (k->inHit[sb]) { k->n1[sb] += f; k->area[sb] += l; } if (k->inHit[sc]) { k->n1[sc] += f; k->area[sc] += l; }
            }
        }

        struct AgreeA { public int* T, S, hitTri, list, num; public Vector3* n1, n0, sumN, sum0, one; public bool* may; public int tris, groups; }

        /// <summary>A corner alone does not face another way (the last part of CrashWork.Lone).</summary>
        public static void Agree(int[] T, int[] S, int[] hitTri, int tris, int[] list, int groups, Vector3[] n1, Vector3[] n0, Vector3[] sumN, Vector3[] sum0, Vector3[] one, int[] num, bool[] may)
        {
            fixed (int* t = T, s = S, h = hitTri, l = list, m = num) fixed (Vector3* n = n1, r = n0, a = sumN, b = sum0, o = one) fixed (bool* y = may)
            {
                var k = new AgreeA { T = t, S = s, hitTri = h, list = l, num = m, n1 = n, n0 = r, sumN = a, sum0 = b, one = o, may = y, tris = tris, groups = groups };
                Do(8, &k);
            }
        }
        [BurstCompile(CompileSynchronously = true, DisableDirectCall = true), AOT.MonoPInvokeCallback(typeof(Kernel))]
        static void AgreeK(IntPtr args)
        {
            var k = (AgreeA*)args; var T = k->T; var S = k->S; var may = k->may; var sumN = k->sumN; var sum0 = k->sum0; var one = k->one; var n0 = k->n0; var n1 = k->n1; var num = k->num;
            for (int pass = 0; pass < 3; pass++)
            {
                for (int j = 0; j < k->groups; j++) { int g = k->list[j]; sumN[g] = default; sum0[g] = default; num[g] = 0; one[g] = n1[g].normalized; }
                for (int j = 0; j < k->tris; j++)
                {
                    int i = k->hitTri[j], a = S[T[i]], b = S[T[i + 1]], c = S[T[i + 2]];
                    if (!may[a] && !may[b] && !may[c]) continue;
                    sumN[a] += one[b] + one[c]; sumN[b] += one[c] + one[a]; sumN[c] += one[a] + one[b];
                    sum0[a] += n0[b] + n0[c]; sum0[b] += n0[c] + n0[a]; sum0[c] += n0[a] + n0[b];
                    num[a] += 2; num[b] += 2; num[c] += 2;
                }
                for (int j = 0; j < k->groups; j++)
                {
                    int g = k->list[j];
                    if (!may[g] || num[g] < 6) continue;
                    float l = sumN[g].magnitude, l0 = sum0[g].magnitude;
                    if (l < 0.90f * num[g] || l0 < 0.95f * num[g] || Vector3.Dot(n0[g], sum0[g]) < 0.97f * l0 || Vector3.Dot(one[g], sumN[g]) > 0.985f * l) continue;
                    n1[g] = sumN[g] * (n1[g].magnitude / l);
                }
            }
        }

        struct StandA { public int* T, S, hitTri, list; public Vector3* stand, to; public Vector2* far; public float* sum; public bool* flat; public int tris, groups; }

        /// <summary>A nose pushed flat has one face: the four rounds of CrashWork.Flat.</summary>
        public static void Stand(int[] T, int[] S, int[] hitTri, int tris, int[] list, int groups, Vector3[] stand, Vector3[] to, Vector2[] far, float[] sum, bool[] flat)
        {
            fixed (int* t = T, s = S, h = hitTri, l = list) fixed (Vector3* a = stand, b = to) fixed (Vector2* f = far) fixed (float* q = sum) fixed (bool* y = flat)
            {
                var k = new StandA { T = t, S = s, hitTri = h, list = l, stand = a, to = b, far = f, sum = q, flat = y, tris = tris, groups = groups };
                Do(9, &k);
            }
        }
        [BurstCompile(CompileSynchronously = true, DisableDirectCall = true), AOT.MonoPInvokeCallback(typeof(Kernel))]
        static void StandK(IntPtr args)
        {
            var k = (StandA*)args; var T = k->T; var S = k->S; var flat = k->flat; var stand = k->stand; var to = k->to; var far = k->far; var sum = k->sum;
            for (int pass = 0; pass < 4; pass++)
            {
                for (int j = 0; j < k->groups; j++) { int g = k->list[j]; if (flat[g]) to[g] = stand[g] * 0.5f; }
                for (int j = 0; j < k->tris; j++)
                {
                    int i = k->hitTri[j], a = S[T[i]], b = S[T[i + 1]], c = S[T[i + 2]];
                    if (!flat[a] && !flat[b] && !flat[c]) continue;
                    Vector3 na = stand[a], nb = stand[b], nc = stand[c];
                    float ab = Mathf.Max(0f, Vector3.Dot(na, nb) - 0.93f), bc = Mathf.Max(0f, Vector3.Dot(nb, nc) - 0.93f), ca = Mathf.Max(0f, Vector3.Dot(nc, na) - 0.93f);
                    if (flat[a]) to[a] += (nb * ab + nc * ca) * 14f;
                    if (flat[b]) to[b] += (na * ab + nc * bc) * 14f;
                    if (flat[c]) to[c] += (na * ca + nb * bc) * 14f;
                    float ka = far[a].x, kb = far[b].x, kc = far[c].x; sum[a] += kb + kc; sum[b] += kc + ka; sum[c] += ka + kb; far[a].y += 2f; far[b].y += 2f; far[c].y += 2f;
                }
                for (int j = 0; j < k->groups; j++) { int g = k->list[j]; if (flat[g]) { stand[g] = to[g].normalized; if (far[g].y > 0f) far[g].x = 0.4f * far[g].x + 0.6f * sum[g] / far[g].y; } }
                for (int j = 0; j < k->groups; j++) { int g = k->list[j]; sum[g] = 0f; far[g].y = 0f; }
            }
        }

        struct ShareA { public int* T, S, hitTri, list, num; public Vector3* turn, to; public bool* dish; public int tris, groups, passes, back; }

        /// <summary>A corner shares how far it turned with its neighbours: the rounds of CrashWork.Even.</summary>
        public static void Share(int[] T, int[] S, int[] hitTri, int tris, int[] list, int groups, Vector3[] turn, Vector3[] to, int[] num, bool[] dish, int passes, bool back)
        {
            fixed (int* t = T, s = S, h = hitTri, l = list, m = num) fixed (Vector3* a = turn, b = to) fixed (bool* d = dish)
            {
                var k = new ShareA { T = t, S = s, hitTri = h, list = l, num = m, turn = a, to = b, dish = d, tris = tris, groups = groups, passes = passes, back = back ? 1 : 0 };
                Do(10, &k);
            }
        }
        [BurstCompile(CompileSynchronously = true, DisableDirectCall = true), AOT.MonoPInvokeCallback(typeof(Kernel))]
        static void ShareK(IntPtr args)
        {
            var k = (ShareA*)args; var T = k->T; var S = k->S; var num = k->num; var turn = k->turn; var to = k->to;
            for (int pass = 0; pass < k->passes; pass++)
            {
                for (int j = 0; j < k->groups; j++) { int g = k->list[j]; if (num[g] != 0) { num[g] = 1; to[g] = default; } }
                for (int j = 0; j < k->tris; j++)
                {
                    int i = k->hitTri[j], a = S[T[i]], b = S[T[i + 1]], c = S[T[i + 2]];
                    if (num[a] == 0 || num[b] == 0 || num[c] == 0) continue;
                    Vector3 sum = turn[a] + turn[b] + turn[c];
                    to[a] += sum - turn[a]; to[b] += sum - turn[b]; to[c] += sum - turn[c];
                    num[a] += 2; num[b] += 2; num[c] += 2;
                }
                for (int j = 0; j < k->groups; j++) { int g = k->list[j]; if (num[g] > 1 && (pass < 2 || k->back != 0 || k->dish[g])) turn[g] = 0.4f * turn[g] + to[g] * (0.6f / (num[g] - 1)); }
            }
        }

        struct TurnedA { public int* T, W, unit; public byte* dark; public Vector3* R, x; public bool* moved, mark; public int nT, lie, turned, any; }

        /// <summary>The triangles of the skin that lie on their face. <paramref name="lie"/>: those that are to lie down again (CrashPull.LieDown, only
        /// points of no hard piece are marked, how many triangles is given back); or else all of them that one sees from behind (Finish).</summary>
        public static int Turned(int[] T, int[] W, byte[] dark, int[] unit, Vector3[] R, Vector3[] x, bool[] moved, bool[] mark, bool lie, out bool any)
        {
            fixed (int* t = T, w = W, u = unit) fixed (byte* d = dark) fixed (Vector3* r = R, v = x) fixed (bool* m = moved, k0 = mark)
            {
                var k = new TurnedA { T = t, W = w, unit = u, dark = d, R = r, x = v, moved = m, mark = k0, nT = T.Length, lie = lie ? 1 : 0 };
                Do(11, &k); any = k.any != 0; return k.turned;
            }
        }
        [BurstCompile(CompileSynchronously = true, DisableDirectCall = true), AOT.MonoPInvokeCallback(typeof(Kernel))]
        static void TurnedK(IntPtr args)
        {
            var k = (TurnedA*)args; var T = k->T; var W = k->W; var R = k->R; var x = k->x; var moved = k->moved; var U1 = k->unit;
            for (int i = 0; i + 2 < k->nT; i += 3)
            {
                if (k->dark[T[i]] != 0) continue;
                int a = W[T[i]], b = W[T[i + 1]], c = W[T[i + 2]]; if (!moved[a] && !moved[b] && !moved[c]) continue;
                Vector3 n0 = Vector3.Cross(R[b] - R[a], R[c] - R[a]), n1 = Vector3.Cross(x[b] - x[a], x[c] - x[a]);
                if (k->lie == 0)
                {
                    if (Vector3.Dot(n0, n1) < 0.15f * n0.magnitude * n1.magnitude) { k->mark[a] = true; k->mark[b] = true; k->mark[c] = true; }
                    continue;
                }
                float m0 = n0.magnitude; if (m0 < 6e-5f || Vector3.Dot(n0, n1) >= -0.1f * m0 * n1.magnitude) continue;      // (a third of a square centimetre)
                k->turned++;
                if (U1[a] < 0) { k->mark[a] = true; k->any = 1; } if (U1[b] < 0) { k->mark[b] = true; k->any = 1; } if (U1[c] < 0) { k->mark[c] = true; k->any = 1; }
            }
        }

        struct NearA { public Vector3* at; public Vector3 p; public int n, best; }

        /// <summary>The place nearest to a point.</summary>
        public static int Near(Vector3[] at, Vector3 p)
        {
            fixed (Vector3* a = at) { var k = new NearA { at = a, p = p, n = at.Length }; Do(12, &k); return k.best; }
        }
        [BurstCompile(CompileSynchronously = true, DisableDirectCall = true), AOT.MonoPInvokeCallback(typeof(Kernel))]
        static void NearK(IntPtr args)
        {
            var k = (NearA*)args; float bd = float.MaxValue; int best = 0; float px = k->p.x, py = k->p.y, pz = k->p.z;
            for (int i = 0; i < k->n; i++)
            {
                float x = k->at[i].x - px, y = k->at[i].y - py, z = k->at[i].z - pz, d = x * x + y * y + z * z;
                if (d < bd) { bd = d; best = i; }
            }
            k->best = best;
        }
    }
}
