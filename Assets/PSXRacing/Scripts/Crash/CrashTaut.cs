using System;
using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// STEEL FOLDS, IT DOES NOT GROW, AND A LAMP DOES NOT BEND AT ALL (owner, 12-28, a green coupe struck at the rear corner:
    /// "Unrealistic damage stretching, especially of lights"). The blows say where each point of the body goes; nothing in them
    /// knew how long the metal between two points is, so a deep dent drew the panel out like rubber: round tail lamps became
    /// bars, the paint ran with them. This is the last word on a bent skin: no line between two of its points gets longer than
    /// sheet metal can (<see cref="MetalMost"/>), the rest of the depth is taken out of the panel round it, which is what a real
    /// panel does; and every lamp, plate and badge keeps its exact shape and only sinks in and tilts.
    /// What a car's skin is made of is worked out once (<see cref="Of"/>), beside the game.
    /// </summary>
    public sealed class CrashTaut
    {
        /// <summary>How much longer than new: painted steel, chrome and rubber, glass. (A triangle's own stretch comes out some
        /// percent over its edges': 8 % is the limit it is checked against.)</summary>
        public const float MetalMost = 1.045f, TrimMost = 1.02f, PaneMost = 1.01f;
        /// <summary>A hard piece longer than this (a bar of light from side to side) is no one piece.</summary>
        const float UnitMost = 0.50f;
        /// <summary>...unless it lights up: a lamp is one piece up to this long; a longer bar of light is lamps of this length side by side.</summary>
        const float LampMost = 0.80f;

        /// <summary>The bezel round a lamp or a plate belongs to it this far out (m): thinner than a finger, it had nowhere to fold to.</summary>
        const float CollarM = 0.032f;
        /// <summary>A shell of its own up to this long that is no painted panel (an exhaust with its tips, a deep lamp unit) is one piece too.</summary>
        const float ShellMost = 0.90f;

        /// <summary>Points of the skin closer than this move together (m): the walls of a panel gap, the slivers a mesh is full of.</summary>
        const float BeadM = 0.012f, BeadMost = 0.030f;
        /// <summary>The coarse net's cells (m): a pull goes through it a hand at a time, not a triangle at a time.</summary>
        const float CellM = 0.11f;

        /// <summary>What moves as one: a bead of near points, or one point on a hard piece's rim. Per place (-1: no skin, or inside a piece).</summary>
        public int[] nodeOf; public int nodes; public Vector3[] at; public int[] count;
        /// <summary>The lines between them: from, to, the way at rest and how long it may become.</summary>
        public int[] a, b; public Vector3[] way; public float[] most;
        /// <summary>...and across the flat triangles: from a corner to the long side opposite it (between two nodes, how far along it).</summary>
        public int[] fa, fb, fc; public float[] ft, fmost; public Vector3[] fway;
        /// <summary>The same between the points themselves: their lines, and the heights of the flat triangles.</summary>
        public int[] pa, pb; public float[] pmost; public int[] qa, qb, qc; public float[] qt, qmost;
        /// <summary>The coarse net: which cell a node is in, the cells' middles and lines, and which cells carry a node how much.</summary>
        public int[] cellOf; public int cells; public int[] ca, cb; public Vector3[] cway; public float[] cmost;
        public int[] near; public float[] share; public const int Near = 5;
        /// <summary>The hard pieces: their places, the nodes on their rims; per place: its piece or -1.</summary>
        public int[][] unit, rim; public int[] unitOf;
        /// <summary>The rims once more in one row each (CrashFast.Pull): from where to where, the node of each point, and its place on the car as made.</summary>
        internal int[] rimAt, rimNode; internal Vector3[] rimRest;
        internal void Rims(Vector3[] R)
        {
            if (rimAt != null) return;
            var at = new int[rim.Length + 1]; for (int u = 0; u < rim.Length; u++) at[u + 1] = at[u] + rim[u].Length;
            var node = new int[at[rim.Length]]; var rest = new Vector3[node.Length];
            for (int u = 0; u < rim.Length; u++) for (int j = 0; j < rim[u].Length; j++) { node[at[u] + j] = nodeOf[rim[u][j]]; rest[at[u] + j] = R[rim[u][j]]; }
            rimNode = node; rimRest = rest; System.Threading.Thread.MemoryBarrier(); rimAt = at;
        }
        /// <summary>Per node: how close it lies to a hard piece's bezel, 1 beside it .. 0 a hand away (and on the piece).</summary>
        public float[] beside; const float BesideM = 0.13f;
        /// <summary>Per vertex: the lamp it belongs to and nothing else (its glass can crack), or -1.</summary>
        public int[] glassOf;
        /// <summary>Per piece: its middle at rest, how big it is.</summary>
        public Vector3[] mid; public float[] size;
        /// <summary>...and whether it lights up (a plate or a badge does not).</summary>
        public bool[] lamp;
        /// <summary>...and whose hole: the ring and the walls round a lamp, that do not face the way its glass does (-1: neither).</summary>
        public int[] well;
        /// <summary>Per loose hard shell (<see cref="CrashSource.stiff"/>): the places of the skin it is held by.</summary>
        public int[][] held;

        public static CrashTaut Of(CrashSource s, CrashHard sheet)
        {
            var t = new CrashTaut();
            var T = s.tris; var W = s.weld; int n = s.wpos.Length, nt = T.Length / 3;
            bool Skin(int w) => s.parentOf[w] == -1 && !s.stiff[s.wcomp[w]];
            // ---- what each triangle is
            var kind = new byte[nt];
            float floor = s.bounds.min.y + 0.10f * s.bounds.size.y;
            for (int i = 0; i < nt; i++)
            {
                int p = T[3 * i], q = T[3 * i + 1], r = T[3 * i + 2];
                if (sheet == null || s.dark[p] != 0) continue;
                byte k = sheet.At((s.uv[p] + s.uv[q] + s.uv[r]) / 3f);
                if (k == CrashHard.Piece)
                {
                    Vector3 A = s.wpos[W[p]], B = s.wpos[W[q]], C = s.wpos[W[r]], f = Vector3.Cross(B - A, C - A);
                    if (f.y < -0.7f * f.magnitude || (A.y + B.y + C.y) / 3f < floor) k = CrashHard.Metal;      // (the pan under the car)
                }
                kind[i] = k;
            }
            // ---- the hard pieces: what hangs together by its triangles
            var up = new int[n]; for (int i = 0; i < n; i++) up[i] = -1;
            int Root(int i) { while (up[i] != i) { up[i] = up[up[i]]; i = up[i]; } return i; }
            for (int i = 0; i < nt; i++)
            {
                if (kind[i] != CrashHard.Piece) continue;
                int p = W[T[3 * i]], q = W[T[3 * i + 1]], r = W[T[3 * i + 2]];
                if (!Skin(p) || !Skin(q) || !Skin(r)) continue;
                if (up[p] < 0) up[p] = p; if (up[q] < 0) up[q] = q; if (up[r] < 0) up[r] = r;
                int a0 = Root(p), b0 = Root(q); if (a0 != b0) up[b0] = a0; int c0 = Root(r); if (c0 != a0) up[c0] = a0;
            }
            var of = new Dictionary<int, int>(); var list = new List<List<int>>();
            for (int i = 0; i < n; i++)
            {
                if (up[i] < 0) continue;
                int r = Root(i);
                if (!of.TryGetValue(r, out int u)) { u = list.Count; of[r] = u; list.Add(new List<int>()); }
                list[u].Add(i);
            }
            t.unitOf = new int[n]; for (int i = 0; i < n; i++) t.unitOf[i] = -1;
            var units = new List<int[]>(); var mids = new List<Vector3>(); var sizes = new List<float>();
            // (a hard field too long for one piece, a grille or a band of trim from side to side: the lamps in it are pieces all the same)
            for (int j = list.Count - 1; j >= 0; j--) if (Big(s, list[j]) > UnitMost) { var l = list[j]; list.RemoveAt(j); Lamps(s, sheet, kind, l, list); }
            foreach (var l in list)
            {
                Vector3 lo = s.wpos[l[0]], hi = lo, sum = Vector3.zero;
                foreach (int i in l) { lo = Vector3.Min(lo, s.wpos[i]); hi = Vector3.Max(hi, s.wpos[i]); sum += s.wpos[i]; }
                Vector3 e = hi - lo; float big = Mathf.Max(e.x, Mathf.Max(e.y, e.z));
                if (l.Count < 3 || big > LampMost) continue;
                foreach (int i in l) t.unitOf[i] = units.Count;
                units.Add(l.ToArray()); mids.Add(sum / l.Count); sizes.Add(big);
            }
            t.Shells(s, kind, sheet != null, units, mids, sizes, Skin);
            t.unit = units.ToArray(); t.mid = mids.ToArray(); t.size = sizes.ToArray();
            // ---- whose glass a vertex is
            var bright = new int[t.unit.Length]; var many = new int[t.unit.Length];
            for (int i = 0; i < nt; i++)
            {
                int u = kind[i] == CrashHard.Piece ? t.unitOf[W[T[3 * i]]] : -1; if (u < 0 || t.unitOf[W[T[3 * i + 1]]] != u || t.unitOf[W[T[3 * i + 2]]] != u) continue;
                many[u]++; if (sheet.Lit((s.uv[T[3 * i]] + s.uv[T[3 * i + 1]] + s.uv[T[3 * i + 2]]) / 3f)) bright[u]++;
            }
            t.lamp = new bool[t.unit.Length]; for (int u = 0; u < t.lamp.Length; u++) t.lamp[u] = 8 * bright[u] >= many[u] && bright[u] > 0;
            // (the light's mask knows the bulbs that burn, not the glass of a turn signal, a fog lamp, a headlamp that is off: a corner lamp stood whole in
            // a nose crushed at 45 mph, 12-29. A hard piece at a car's corner that looks outward is one of these, or a black opening, where a crack is not seen)
            var looks = new Vector3[t.unit.Length];
            for (int i = 0; i < nt; i++)
            {
                int u = kind[i] == CrashHard.Piece ? t.unitOf[W[T[3 * i]]] : -1; if (u < 0) continue;
                Vector3 p = s.wpos[W[T[3 * i]]]; looks[u] += Vector3.Cross(s.wpos[W[T[3 * i + 1]]] - p, s.wpos[W[T[3 * i + 2]]] - p);
            }
            for (int u = 0; u < t.lamp.Length; u++)
            {
                if (t.lamp[u] || t.unit[u].Length == 0) continue;
                Vector3 o = t.mid[u], l = looks[u].normalized; float side = Mathf.Abs(o.x), end = o.z < s.bounds.center.z ? -1f : 1f, off = end < 0f ? o.z - s.bounds.min.z : s.bounds.max.z - o.z;
                t.lamp[u] = side > 0.38f && off < 0.75f && t.size[u] > 0.05f && t.size[u] < 0.55f && o.y > s.bounds.min.y + 0.12f && Mathf.Abs(l.y) < 0.8f && (l.z * end > 0.25f || l.x * Mathf.Sign(o.x) > 0.7f);
            }
            t.glassOf = new int[W.Length]; for (int i = 0; i < W.Length; i++) t.glassOf[i] = -2;
            for (int i = 0; i < nt; i++)
                for (int e = 0; e < 3; e++)
                {
                    int v = T[3 * i + e], u = kind[i] == CrashHard.Piece ? t.unitOf[W[v]] : -1; if (u >= 0 && !t.lamp[u]) u = -1;      // (a plate is no lamp)
                    t.glassOf[v] = t.glassOf[v] == -2 || t.glassOf[v] == u ? u : -1;
                }
            t.Collar(s);
            var faces = new Vector3[t.unit.Length];
            for (int i = 0; i < W.Length; i++) if (t.glassOf[i] >= 0) faces[t.glassOf[i]] += s.nrm[i];
            for (int u = 0; u < faces.Length; u++) faces[u] = faces[u].normalized;
            t.well = new int[W.Length];
            for (int i = 0; i < W.Length; i++) { int u = t.unitOf[W[i]]; t.well[i] = u >= 0 && t.lamp[u] && t.glassOf[i] != u && Vector3.Dot(s.nrm[i], faces[u]) < 0.75f ? u : -1; }
            // (the mark is a number of the vertex, and a triangle that has it at one corner only runs through every number between: a lamp whose
            // glass shares a vertex with the paint keeps to what the light's own mask knows of it)
            for (bool more = true; more;)
            {
                more = false;
                for (int i = 0; i < nt; i++)
                {
                    int p = T[3 * i], q = T[3 * i + 1], r = T[3 * i + 2], u = t.glassOf[p]; if (u == t.glassOf[q] && u == t.glassOf[r]) continue;
                    t.glassOf[p] = t.glassOf[q] = t.glassOf[r] = -1; more = true;
                }
            }
            // ---- the lines
            var key = new long[T.Length]; var lim = new byte[T.Length]; int m = 0;
            for (int i = 0; i < nt; i++)
                for (int e = 0; e < 3; e++)
                {
                    int p = W[T[3 * i + e]], q = W[T[3 * i + (e + 1) % 3]];
                    if (p == q || !Skin(p) || !Skin(q) || t.unitOf[p] >= 0 && t.unitOf[p] == t.unitOf[q]) continue;
                    key[m] = p < q ? ((long)p << 32) | (uint)q : ((long)q << 32) | (uint)p; lim[m++] = kind[i];
                }
            Array.Sort(key, lim, 0, m);
            int c = -1;
            for (int i = 0; i < m; i++)
                if (i > 0 && key[i] == key[c]) { if (lim[i] == CrashHard.Metal) lim[c] = CrashHard.Metal; }      // (where glass meets steel the steel gives)
                else { c++; key[c] = key[i]; lim[c] = lim[i]; }
            m = c + 1;
            t.Beads(s, key, lim, m, Skin);
            t.Flats(s, kind);
            t.Net();
            t.Beside();
            t.Hold(s);
            return t;
        }

        /// <summary>Loose shells that bend with the skin (<see cref="CrashSource"/> drives the wide ones place by place) but are made of steel tube
        /// or a lamp's housing: whole pieces.</summary>
        void Shells(CrashSource s, byte[] kind, bool known, List<int[]> units, List<Vector3> mids, List<float> sizes, Func<int, bool> skin)
        {
            whole = units.Count; if (!known) return;
            int cs = s.stiff.Length; var all = new float[cs]; var paint = new float[cs]; var lo = new Vector3[cs]; var hi = new Vector3[cs]; var num = new int[cs];
            for (int c = 0; c < cs; c++) { lo[c] = Vector3.one * 1e6f; hi[c] = -lo[c]; }
            for (int i = 0; i < kind.Length; i++)
            {
                int p = s.weld[s.tris[3 * i]], q = s.weld[s.tris[3 * i + 1]], r = s.weld[s.tris[3 * i + 2]], c = s.wcomp[p];
                float ar = Vector3.Cross(s.wpos[q] - s.wpos[p], s.wpos[r] - s.wpos[p]).magnitude; all[c] += ar; if (kind[i] == CrashHard.Metal) paint[c] += ar;
            }
            var hard = new int[cs];
            for (int i = 0; i < s.wpos.Length; i++) { int c = s.wcomp[i]; if (!skin(i)) continue; num[c]++; if (unitOf[i] >= 0) hard[c]++; lo[c] = Vector3.Min(lo[c], s.wpos[i]); hi[c] = Vector3.Max(hi[c], s.wpos[i]); }
            for (int c = 0; c < cs; c++)
            {
                Vector3 e = hi[c] - lo[c]; float big = Mathf.Max(e.x, Mathf.Max(e.y, e.z));
                // (a lamp that is a shell of its own, its back painted: no line holds it to anything, it is whole all the same)
                if (num[c] < 4 || big > ShellMost || paint[c] > 0.5f * all[c] && 10 * hard[c] < 9 * num[c]) continue;
                var l = new List<int>(num[c]); for (int i = 0; i < s.wpos.Length; i++) if (s.wcomp[i] == c && skin(i)) l.Add(i);
                for (int u = 0; u < whole; u++) if (units[u].Length > 0 && s.wcomp[units[u][0]] == c) units[u] = Array.Empty<int>();
                foreach (int i in l) unitOf[i] = units.Count;
                units.Add(l.ToArray()); mids.Add(0.5f * (lo[c] + hi[c])); sizes.Add(big);
            }
        }
        static float Big(CrashSource s, List<int> l)
        {
            Vector3 lo = s.wpos[l[0]], hi = lo; foreach (int i in l) { lo = Vector3.Min(lo, s.wpos[i]); hi = Vector3.Max(hi, s.wpos[i]); }
            Vector3 e = hi - lo; return Mathf.Max(e.x, Mathf.Max(e.y, e.z));
        }

        /// <summary>What lights up in a hard field, each lamp by itself; one longer than <see cref="LampMost"/> in equal lengths across the car.</summary>
        static void Lamps(CrashSource s, CrashHard sheet, byte[] kind, List<int> field, List<List<int>> into)
        {
            if (sheet == null) return;
            var T = s.tris; var W = s.weld; var up = new Dictionary<int, int>(); foreach (int i in field) up[i] = -1;
            int Root(int i) { while (up[i] != i) { up[i] = up[up[i]]; i = up[i]; } return i; }
            for (int i = 0; i < kind.Length; i++)
            {
                int p = W[T[3 * i]], q = W[T[3 * i + 1]], r = W[T[3 * i + 2]];
                if (kind[i] != CrashHard.Piece || !up.ContainsKey(p) || !up.ContainsKey(q) || !up.ContainsKey(r) || !sheet.Lit((s.uv[T[3 * i]] + s.uv[T[3 * i + 1]] + s.uv[T[3 * i + 2]]) / 3f)) continue;
                if (up[p] < 0) up[p] = p; if (up[q] < 0) up[q] = q; if (up[r] < 0) up[r] = r;
                int a0 = Root(p), b0 = Root(q); if (a0 != b0) up[b0] = a0; int c0 = Root(r); if (c0 != a0) up[c0] = a0;
            }
            var by = new SortedDictionary<int, List<int>>();
            foreach (int i in field) { if (up[i] < 0) continue; int r = Root(i); if (!by.TryGetValue(r, out var l)) by[r] = l = new List<int>(); l.Add(i); }
            foreach (var l in by.Values)
            {
                float big = Big(s, l); if (big <= LampMost) { into.Add(l); continue; }
                float lo = float.MaxValue, hi = float.MinValue; foreach (int i in l) { lo = Mathf.Min(lo, s.wpos[i].x); hi = Mathf.Max(hi, s.wpos[i].x); }
                int n = Mathf.CeilToInt((hi - lo) / LampMost); if (n < 2) continue;
                var part = new List<int>[n]; for (int k = 0; k < n; k++) part[k] = new List<int>();
                foreach (int i in l) part[Mathf.Min(n - 1, (int)((s.wpos[i].x - lo) / (hi - lo) * n))].Add(i);
                foreach (var k in part) if (k.Count > 2) into.Add(k);
            }
        }

        /// <summary>From this piece on they are whole shells.</summary>
        public int whole;

        /// <summary>...the piece is the bowl of a lamp, hidden under its lid or behind the bumper (<see cref="CrashSource.well"/>).</summary>
        public bool[] bowl;

        void Collar(CrashSource s)
        {
            int n = s.wpos.Length; var R = s.wpos; var T = s.tris; var W = s.weld;
            // (not the bowl of a pop-up lamp: it lies under its lid and is driven back by itself, the opening in the paint stays)
            bowl = new bool[unit.Length];
            if (s.well != null) for (int u = 0; u < whole; u++) { int k = 0; foreach (int i in unit[u]) if (s.well[i]) k++; bowl[u] = 4 * k > unit[u].Length; if (bowl[u]) Free(s, u); }
            var far = new float[n]; var of = new int[n]; for (int i = 0; i < n; i++) { far[i] = unitOf[i] >= 0 && unitOf[i] < whole && !bowl[unitOf[i]] ? 0f : float.MaxValue; of[i] = unitOf[i]; }
            for (bool more = true; more;)
            {
                more = false;
                for (int i = 0; i < T.Length; i++)
                {
                    int p = W[T[i]], q = W[T[i % 3 == 2 ? i - 2 : i + 1]]; if (far[p] > far[q]) { int o = p; p = q; q = o; }
                    if (far[p] >= CollarM || unitOf[q] >= 0 || s.parentOf[q] != -1 || s.stiff[s.wcomp[q]]) continue;
                    float d = far[p] + (R[p] - R[q]).magnitude; if (d >= CollarM || d >= far[q] - 1e-6f) continue;
                    far[q] = d; of[q] = of[p]; more = true;
                }
            }
            var add = new List<int>[unit.Length];
            for (int i = 0; i < n; i++) if (unitOf[i] < 0 && of[i] >= 0) (add[of[i]] ??= new List<int>()).Add(i);
            for (int u = 0; u < unit.Length; u++) if (add[u] != null) { foreach (int i in add[u]) unitOf[i] = u; add[u].AddRange(unit[u]); unit[u] = add[u].ToArray(); }
        }

        /// <summary>The lip of the opening a pop-up lamp lies in is paint: from the opening's edge down to here (m) it goes with the skin,
        /// only the bowl under it is driven back.</summary>
        const float LipM = 0.05f;
        /// <summary>A triangle's height is held as a line of its own up to here (the height over its shortest side; 1 = the side IS the height).
        /// At 0.75 a half-inch band along a sill or a wheel well could slide along itself by its own width and no line said so (12-29).</summary>
        const float Steep = 0.95f;
        void Free(CrashSource s, int u)
        {
            var R = s.wpos; var T = s.tris; var W = s.weld; var far = new Dictionary<int, float>();
            for (bool more = true; more;)
            {
                more = false;
                for (int i = 0; i < T.Length; i++)
                {
                    int p = W[T[i]], q = W[T[i % 3 == 2 ? i - 2 : i + 1]];
                    for (int k = 0; k < 2; k++)
                    {
                        int o = p; p = q; q = o; if (unitOf[q] != u) continue;      // (q: in the bowl, p: outside it or nearer to its edge)
                        float d; if (unitOf[p] == u) { if (!far.TryGetValue(p, out d)) continue; } else d = s.parentOf[p] == -1 && s.wcomp[p] == s.wcomp[q] ? 0f : 1f;
                        if (unitOf[p] == u) d += (R[p] - R[q]).magnitude;
                        if (d > LipM || far.TryGetValue(q, out float was) && was <= d + 1e-6f) continue;
                        far[q] = d; more = true;
                    }
                }
            }
            var l = new List<int>(); foreach (int i in unit[u]) if (far.ContainsKey(i)) unitOf[i] = -1; else l.Add(i);
            unit[u] = l.ToArray();
        }

        /// <summary>Near points become one node, shortest lines first; what is left between two nodes are the lines.</summary>
        void Beads(CrashSource s, long[] key, byte[] lim, int m, Func<int, bool> skin)
        {
            int n = s.wpos.Length; var R = s.wpos;
            var up = new int[n]; var lo = new Vector3[n]; var hi = new Vector3[n];
            for (int i = 0; i < n; i++) { up[i] = i; lo[i] = hi[i] = R[i]; }
            int Root(int i) { while (up[i] != i) { up[i] = up[up[i]]; i = up[i]; } return i; }
            var len = new float[m]; var ord = new int[m]; int k = 0;
            for (int e = 0; e < m; e++)
            {
                float l = (R[(int)(key[e] >> 32)] - R[(int)(key[e] & 0xffffffffL)]).magnitude;
                if (l < BeadM) { len[k] = l; ord[k++] = e; }
            }
            Array.Sort(len, ord, 0, k);
            for (int q = 0; q < k; q++)
            {
                int p = (int)(key[ord[q]] >> 32), r = (int)(key[ord[q]] & 0xffffffffL);
                if (unitOf[p] >= 0 || unitOf[r] >= 0) continue;      // (a rim's points turn with their piece)
                p = Root(p); r = Root(r); if (p == r) continue;
                Vector3 l = Vector3.Min(lo[p], lo[r]), h = Vector3.Max(hi[p], hi[r]);
                if ((h - l).sqrMagnitude > BeadMost * BeadMost) continue;
                up[r] = p; lo[p] = l; hi[p] = h;
            }
            // ---- which points of a hard piece are its rim
            var onRim = new bool[n];
            for (int e = 0; e < m; e++) { int p = (int)(key[e] >> 32), r = (int)(key[e] & 0xffffffffL); onRim[p] |= unitOf[p] >= 0; onRim[r] |= unitOf[r] >= 0; }
            // (a whole shell hangs on nothing: its outer end, which was struck, says where it goes)
            for (int u = whole; u < unit.Length; u++)
            {
                float z0 = float.MaxValue, z1 = -float.MaxValue; foreach (int i in unit[u]) { z0 = Mathf.Min(z0, R[i].z); z1 = Mathf.Max(z1, R[i].z); }
                bool tail = z0 + z1 > 2f * s.bounds.center.z; float cut = tail ? z1 - 0.4f * (z1 - z0) : z0 + 0.4f * (z1 - z0);
                foreach (int i in unit[u]) onRim[i] = tail ? R[i].z >= cut : R[i].z <= cut;
            }
            nodeOf = new int[n]; var pos = new List<Vector3>(); var num = new List<int>(); var no = new int[n]; for (int i = 0; i < n; i++) no[i] = -1;
            for (int i = 0; i < n; i++)
            {
                nodeOf[i] = -1;
                if (!skin(i) || unitOf[i] >= 0 && !onRim[i]) continue;
                int r = Root(i); if (no[r] < 0) { no[r] = pos.Count; pos.Add(Vector3.zero); num.Add(0); }
                nodeOf[i] = no[r]; pos[no[r]] += R[i]; num[no[r]]++;
            }
            nodes = pos.Count; at = pos.ToArray(); count = num.ToArray();
            for (int i = 0; i < nodes; i++) at[i] /= count[i];
            rim = new int[unit.Length][];
            for (int u = 0; u < unit.Length; u++) { var l = new List<int>(); foreach (int i in unit[u]) if (onRim[i]) l.Add(i); rim[u] = l.ToArray(); }
            // ---- the points' own lines, for the last strokes (CrashPull.Finish)
            pa = new int[m]; pb = new int[m]; pmost = new float[m];
            for (int e = 0; e < m; e++) { pa[e] = (int)(key[e] >> 32); pb[e] = (int)(key[e] & 0xffffffffL); pmost[e] = Mathf.Max(0.001f, (R[pa[e]] - R[pb[e]]).magnitude) * (lim[e] == CrashHard.Pane ? PaneMost : lim[e] == CrashHard.Metal ? MetalMost : TrimMost); }
            // ---- one line between two nodes, from middle to middle: a node's points turn with the sheet round it (CrashPull), so nothing between
            // them is asked twice (moved without a turn, all the turning of a fold fell on the narrow triangles between two nodes, 12-29)
            var k2 = new long[m]; var l2 = new byte[m]; int m2 = 0;
            for (int e = 0; e < m; e++)
            {
                int p = nodeOf[(int)(key[e] >> 32)], r = nodeOf[(int)(key[e] & 0xffffffffL)]; if (p < 0 || r < 0 || p == r) continue;
                k2[m2] = p < r ? ((long)p << 32) | (uint)r : ((long)r << 32) | (uint)p; l2[m2++] = lim[e];
            }
            Array.Sort(k2, l2, 0, m2);
            var A = new List<int>(m2); var B = new List<int>(m2); var V = new List<Vector3>(m2); var M = new List<float>(m2);
            for (int i = 0; i < m2;)
            {
                int j = i; bool steel = false, pane = false; for (; j < m2 && k2[j] == k2[i]; j++) { steel |= l2[j] == CrashHard.Metal; pane |= l2[j] == CrashHard.Pane; }
                int p = (int)(k2[i] >> 32), r = (int)(k2[i] & 0xffffffffL); Vector3 v = at[r] - at[p];
                A.Add(p); B.Add(r); V.Add(v); M.Add(Mathf.Max(0.0005f, v.magnitude) * (steel ? MetalMost : pane ? PaneMost : TrimMost));
                i = j;
            }
            a = A.ToArray(); b = B.ToArray(); way = V.ToArray(); most = M.ToArray();
        }

        /// <summary>A long flat triangle can grow three times as wide while none of its sides gets longer by a hair: its height is a line too.</summary>
        void Flats(CrashSource s, byte[] kind)
        {
            var T = s.tris; var W = s.weld;
            var A = new List<int>(); var B = new List<int>(); var C = new List<int>(); var X = new List<float>(); var V = new List<Vector3>(); var M = new List<float>(); var had = new HashSet<(int, int, int)>();
            for (int i = 0; i + 2 < T.Length; i += 3)
            {
                int p = W[T[i]], q = W[T[i + 1]], r = W[T[i + 2]]; if (unitOf[p] >= 0 && unitOf[p] == unitOf[q] && unitOf[q] == unitOf[r]) continue;
                int a0 = nodeOf[p], b0 = nodeOf[q], c0 = nodeOf[r]; if (a0 < 0 || b0 < 0 || c0 < 0 || a0 == b0 || b0 == c0 || a0 == c0) continue;
                float lp = (at[b0] - at[c0]).sqrMagnitude, lq = (at[c0] - at[a0]).sqrMagnitude, lr = (at[a0] - at[b0]).sqrMagnitude;
                if (lq > lp && lq >= lr) { int o = a0; a0 = b0; b0 = c0; c0 = o; } else if (lr > lp && lr > lq) { int o = c0; c0 = b0; b0 = a0; a0 = o; }      // (a0: the corner opposite the longest side)
                if (!had.Add((a0, Mathf.Min(b0, c0), Mathf.Max(b0, c0)))) continue;
                Vector3 e = at[c0] - at[b0]; float l = e.sqrMagnitude; if (l < 1e-8f) continue;
                float t = Vector3.Dot(at[a0] - at[b0], e) / l; if (t < 0.02f || t > 0.98f) continue;
                Vector3 way = at[b0] + e * t - at[a0]; float h = way.magnitude; if (h > Steep * Mathf.Sqrt(Mathf.Min((at[a0] - at[b0]).sqrMagnitude, (at[a0] - at[c0]).sqrMagnitude))) continue;
                byte k = kind[i / 3];
                A.Add(a0); B.Add(b0); C.Add(c0); X.Add(t); V.Add(way); M.Add(Mathf.Max(h, 0.002f) * (k == CrashHard.Pane ? PaneMost : k == CrashHard.Metal ? MetalMost + 0.01f : TrimMost));
            }
            var a1 = new List<int>(); var b1 = new List<int>(); var c1 = new List<int>(); var t1 = new List<float>(); var m1 = new List<float>(); var R = s.wpos;
            for (int i = 0; i + 2 < T.Length; i += 3)
            {
                int p = W[T[i]], q = W[T[i + 1]], r = W[T[i + 2]]; if (nodeOf[p] < 0 || nodeOf[q] < 0 || nodeOf[r] < 0 || unitOf[p] >= 0 && unitOf[p] == unitOf[q] && unitOf[q] == unitOf[r]) continue;
                float lp = (R[q] - R[r]).sqrMagnitude, lq = (R[r] - R[p]).sqrMagnitude, lr = (R[p] - R[q]).sqrMagnitude;
                if (lq > lp && lq >= lr) { int o = p; p = q; q = r; r = o; } else if (lr > lp && lr > lq) { int o = r; r = q; q = p; p = o; }
                Vector3 e = R[r] - R[q]; float l = e.sqrMagnitude; if (l < 1e-8f) continue;
                float t = Vector3.Dot(R[p] - R[q], e) / l; if (t < 0.02f || t > 0.98f) continue;
                float h = (R[q] + e * t - R[p]).magnitude; if (h > Steep * Mathf.Sqrt(Mathf.Min((R[p] - R[q]).sqrMagnitude, (R[p] - R[r]).sqrMagnitude))) continue;
                byte k = kind[i / 3]; a1.Add(p); b1.Add(q); c1.Add(r); t1.Add(t); m1.Add(Mathf.Max(h, 0.002f) * (k == CrashHard.Pane ? PaneMost : k == CrashHard.Metal ? MetalMost + 0.01f : TrimMost));
            }
            qa = a1.ToArray(); qb = b1.ToArray(); qc = c1.ToArray(); qt = t1.ToArray(); qmost = m1.ToArray();
            fa = A.ToArray(); fb = B.ToArray(); fc = C.ToArray(); ft = X.ToArray(); fway = V.ToArray(); fmost = M.ToArray();
        }

        void Beside()
        {
            var far = new float[nodes]; for (int i = 0; i < nodes; i++) far[i] = float.MaxValue;
            for (int u = 0; u < whole; u++) foreach (int i in rim[u]) far[nodeOf[i]] = 0f;
            for (bool more = true; more;)
            {
                more = false;
                for (int e = 0; e < a.Length; e++)
                {
                    float d = way[e].magnitude; int p = far[a[e]] <= far[b[e]] ? a[e] : b[e], q = p == a[e] ? b[e] : a[e];
                    if (far[p] > BesideM || far[p] + d >= far[q] - 1e-6f) continue;
                    far[q] = far[p] + d; more = true;
                }
            }
            beside = new float[nodes]; for (int i = 0; i < nodes; i++) beside[i] = far[i] <= 0f || far[i] >= BesideM ? 0f : 1f - far[i] / BesideM;
        }

        /// <summary>The same skin in cells of a hand's breadth: what lies in one and hangs together there.</summary>
        void Net()
        {
            var up = new int[nodes]; for (int i = 0; i < nodes; i++) up[i] = i;
            int Root(int i) { while (up[i] != i) { up[i] = up[up[i]]; i = up[i]; } return i; }
            var of = new int[nodes]; for (int i = 0; i < nodes; i++) of[i] = -1;
            for (int u = 0; u < rim.Length; u++) foreach (int i in rim[u]) of[nodeOf[i]] = u;
            Vector3Int Cell(Vector3 p) => new Vector3Int(Mathf.FloorToInt(p.x / CellM + 0.37f), Mathf.FloorToInt(p.y / CellM + 0.21f), Mathf.FloorToInt(p.z / CellM + 0.43f));
            for (int e = 0; e < a.Length; e++) if (of[a[e]] == of[b[e]] && (of[a[e]] >= 0 || Cell(at[a[e]]) == Cell(at[b[e]]))) { int p = Root(a[e]), r = Root(b[e]); if (p != r) up[r] = p; }
            for (int u = 0; u < rim.Length; u++) for (int i = 1; i < rim[u].Length; i++) { int p = Root(nodeOf[rim[u][0]]), r = Root(nodeOf[rim[u][i]]); if (p != r) up[r] = p; }
            cellOf = new int[nodes]; var no = new int[nodes]; for (int i = 0; i < nodes; i++) no[i] = -1;
            var mid = new List<Vector3>(); var num = new List<int>();
            for (int i = 0; i < nodes; i++) { int r = Root(i); if (no[r] < 0) { no[r] = mid.Count; mid.Add(Vector3.zero); num.Add(0); } cellOf[i] = no[r]; mid[no[r]] += at[i]; num[no[r]]++; }
            cells = mid.Count; for (int i = 0; i < cells; i++) mid[i] /= num[i];
            var k = new long[a.Length]; int m = 0;
            for (int e = 0; e < a.Length; e++) { int p = cellOf[a[e]], r = cellOf[b[e]]; if (p != r) k[m++] = p < r ? ((long)p << 32) | (uint)r : ((long)r << 32) | (uint)p; }
            Array.Sort(k, 0, m); int c = 0; for (int i = 0; i < m; i++) if (i == 0 || k[i] != k[i - 1]) k[c++] = k[i];
            ca = new int[c]; cb = new int[c]; cway = new Vector3[c]; cmost = new float[c];
            var by = new List<int>[cells]; for (int i = 0; i < cells; i++) by[i] = new List<int> { i };
            for (int i = 0; i < c; i++)
            {
                int p = ca[i] = (int)(k[i] >> 32), r = cb[i] = (int)(k[i] & 0xffffffffL);
                cway[i] = mid[r] - mid[p]; cmost[i] = cway[i].magnitude * MetalMost + 0.002f; by[p].Add(r); by[r].Add(p);
            }
            near = new int[nodes * Near]; share = new float[nodes * Near];
            for (int i = 0; i < nodes; i++)
            {
                int own = cellOf[i], o = i * Near; float sum = 0f;
                for (int q = 0; q < Near; q++) near[o + q] = own;
                foreach (int x in by[own])
                {
                    float d = (mid[x] - at[i]).magnitude, w = Mathf.Max(0f, 1f - d / (1.9f * CellM)); w *= w; if (x == own) w += 0.02f; if (of[i] >= 0 && x != own) continue;
                    int low = 0; for (int q = 1; q < Near; q++) if (share[o + q] < share[o + low]) low = q;
                    if (w > share[o + low]) { share[o + low] = w; near[o + low] = x; }
                }
                for (int q = 0; q < Near; q++) sum += share[o + q];
                for (int q = 0; q < Near; q++) share[o + q] /= sum;
            }
        }

        /// <summary>What a loose hard shell is screwed to: the dozen places of the skin nearest to it.</summary>
        void Hold(CrashSource s)
        {
            held = new int[s.stiff.Length][];
            const int Most = 12;
            var d = new float[Most]; var at = new int[Most];
            for (int c = 0; c < held.Length; c++)
            {
                if (!s.stiff[c] || s.inner != null && s.inner[c]) continue;
                Vector3 lo = s.lampLo[c], hi = s.lampHi[c]; int k = 0;
                for (int i = 0; i < s.wpos.Length; i++)
                {
                    if (s.stiff[s.wcomp[i]] || s.parentOf[i] != -1) continue;
                    Vector3 p = s.wpos[i], q = Vector3.Max(Vector3.Max(lo - p, p - hi), Vector3.zero); float r = q.sqrMagnitude;
                    if (r > 0.04f || k == Most && r >= d[k - 1]) continue;
                    int j = k < Most ? k++ : k - 1;
                    while (j > 0 && d[j - 1] > r) { d[j] = d[j - 1]; at[j] = at[j - 1]; j--; }
                    d[j] = r; at[j] = i;
                }
                if (k == 0) continue;
                held[c] = new int[k]; Array.Copy(at, held[c], k);
            }
        }
    }

    /// <summary>One car's sheet being pulled straight (its arrays are kept for the next hit). Off the main thread.</summary>
    public sealed class CrashPull
    {
        Vector3[] U = Array.Empty<Vector3>(), U0 = Array.Empty<Vector3>(), M = Array.Empty<Vector3>(), C = Array.Empty<Vector3>(), C0 = Array.Empty<Vector3>();
        float[] give = Array.Empty<float>(), mass = Array.Empty<float>(), cgive = Array.Empty<float>(); int[] act = Array.Empty<int>(), flat = Array.Empty<int>(), cnum = Array.Empty<int>(); int flats; bool[] on = Array.Empty<bool>();
        /// <summary>How far a lamp was turned out of its place: the sine of half the angle.</summary>
        public float Tipped(int u) { if (u >= turn.Length || !unitOn[u]) return 0f; var q = turn[u]; return Mathf.Sqrt(q.x * q.x + q.y * q.y); }
        Quaternion[] turn = Array.Empty<Quaternion>(); bool[] unitOn = Array.Empty<bool>();
        /// <summary>How much each hard piece would have been bent by the blow (a part of its size; 0: not at all): what cracks its glass.</summary>
        public float[] strain = Array.Empty<float>();
        /// <summary>The last run: fine passes, lines looked at, and how far over its limit the longest one still is (1 = none).</summary>
        public int passes, lines; public float left;
        public static int Coarse = 60, Fine = 60, More = 140, Last = 12;
        public static float MoreFrom = 1.25f;
        /// <summary>A pull a little further than asked settles in half the passes.</summary>
        public static float Over = 1.6f;

        /// <summary><paramref name="x"/>: where the blows put each place, and where it ends up. <paramref name="heavy"/>: how hard a place is to move (0 easy .. 1).</summary>
        public void Run(CrashSource s, CrashTaut t, Vector3[] x, bool[] moved, float[] heavy)
        {
            var R = s.wpos; int n = R.Length, N = t.nodes;
            if (U.Length != N || strain.Length != t.unit.Length)
            {
                U = new Vector3[N]; U0 = new Vector3[N]; M = new Vector3[N]; mass = new float[N]; give = new float[N]; on = new bool[N]; act = new int[t.a.Length]; flat = new int[t.fa.Length];
                C = new Vector3[t.cells]; C0 = new Vector3[t.cells]; cgive = new float[t.cells]; cnum = new int[t.cells];
                turn = new Quaternion[t.unit.Length]; unitOn = new bool[t.unit.Length]; strain = new float[t.unit.Length];
            }
            passes = lines = 0; left = 1f;
            Array.Clear(U, 0, N); Array.Clear(give, 0, N); Array.Clear(on, 0, N); Array.Clear(strain, 0, strain.Length);
            Vector3 lo = Vector3.one * 1e9f, hi = -lo;
            for (int i = 0; i < n; i++)
            {
                int k = t.nodeOf[i]; if (k < 0) continue;
                U[k] += x[i] - R[i]; give[k] += heavy[i];
                if (moved[i]) { on[k] = true; lo = Vector3.Min(lo, R[i]); hi = Vector3.Max(hi, R[i]); }
            }
            if (lo.x > 1e8f) return;
            for (int k = 0; k < N; k++) { float q = 1f / t.count[k]; U[k] *= q; give[k] = 1f - 0.8f * give[k] * q; }
            // the hard pieces first: their shape as they were made
            for (int u = 0; u < t.unit.Length; u++)
            {
                unitOn[u] = false; turn[u] = Quaternion.identity;
                foreach (int i in t.unit[u]) if (moved[i]) { unitOn[u] = true; break; }
                if (unitOn[u]) { strain[u] = Strain(R, x, t.unit[u]); Rigid(R, t, u, 10); }
            }
            // ---- coarse: a hand's breadth at a time, or a pull would not get past the panel it is in
            Array.Clear(C0, 0, t.cells); Array.Clear(cgive, 0, t.cells); Array.Clear(cnum, 0, t.cells);
            for (int k = 0; k < N; k++) { int c = t.cellOf[k]; C0[c] += U[k]; cgive[c] += give[k]; cnum[c]++; }
            for (int c = 0; c < t.cells; c++) { C0[c] /= cnum[c]; cgive[c] /= cnum[c]; C[c] = C0[c]; }
            Relax(t.ca, t.cb, t.cway, t.cmost, C, cgive, null, t.ca.Length, Coarse, null, null);
            for (int c = 0; c < t.cells; c++) C[c] -= C0[c];
            for (int k = 0; k < N; k++)
            {
                Vector3 d = Vector3.zero; int o = k * CrashTaut.Near;
                for (int q = 0; q < CrashTaut.Near; q++) d += C[t.near[o + q]] * t.share[o + q];
                if (d.sqrMagnitude > 1e-9f) { U[k] += d; on[k] = true; }
            }
            for (int u = 0; u < t.unit.Length; u++) { if (!unitOn[u]) foreach (int i in t.rim[u]) if (on[t.nodeOf[i]]) { unitOn[u] = true; break; } if (unitOn[u]) Rigid(R, t, u, 6); }
            // ---- fine: line by line, an arm's length round what moved
            lo -= Vector3.one * 0.5f; hi += Vector3.one * 0.5f;
            for (int e = 0; e < t.a.Length; e++)
            {
                Vector3 p = t.at[t.a[e]];
                if (p.x > lo.x && p.y > lo.y && p.z > lo.z && p.x < hi.x && p.y < hi.y && p.z < hi.z) act[lines++] = e;
            }
            flats = 0;
            for (int e = 0; e < t.fa.Length; e++)
            {
                Vector3 p = t.at[t.fa[e]];
                if (p.x > lo.x && p.y > lo.y && p.z > lo.z && p.x < hi.x && p.y < hi.y && p.z < hi.z) flat[flats++] = e;
            }
            // (the metal comes to the lamp more than the lamp to the metal; and at the end only the metal still moves)
            foreach (var l in t.rim) foreach (int i in l) give[t.nodeOf[i]] = 0.2f;
            Array.Copy(U, U0, N);
            // (where a strip is still a quarter too long after that, mostly between a corner lamp and the wheel's opening, the pull goes on, 12-29:
            // strips of 2 to 4 in stretched over 1.5 times on seven shells, gone or shorter)
            if (Relax(t.a, t.b, t.way, t.most, U, give, act, lines, Fine, R, t) > MoreFrom) Relax(t.a, t.b, t.way, t.most, U, give, act, lines, More, R, t);
            Calm(t);
            if (Slim < 9f) for (int u = 0; u < t.whole; u++) if (unitOn[u]) InWith(R, t, u);
            foreach (var l in t.rim) foreach (int i in l) give[t.nodeOf[i]] = 0f;
            left = Relax(t.a, t.b, t.way, t.most, U, give, act, lines, Last, null, t);
            Turns(t);
            for (int i = 0; i < n; i++)
            {
                int k = t.nodeOf[i]; if (k < 0) continue;
                if (U[k].sqrMagnitude <= 1e-8f) { x[i] = R[i]; continue; }
                x[i] = t.count[k] > 1 && t.unitOf[i] < 0 ? t.at[k] + U[k] + way[k] * (R[i] - t.at[k]) : R[i] + U[k]; moved[i] = true;
            }
            // (and what lies inside a rim, exactly where the piece is)
            for (int u = 0; u < t.unit.Length; u++)
            {
                if (!unitOn[u] || t.rim[u].Length == 0) continue;
                Middle(R, t, u, out Vector3 c0, out Vector3 c);
                foreach (int i in t.unit[u]) { x[i] = c + turn[u] * (R[i] - c0); moved[i] = true; }
            }
        }

        float Relax(int[] A, int[] B, Vector3[] V, float[] L, Vector3[] u, float[] w, int[] pick, int m, int most, Vector3[] R, CrashTaut t)
        {
            bool rims = t != null && R != null; if (rims) t.Rims(R);
            float worst = CrashFast.Pull(A, B, V, L, u, w, pick, m, most, Over, t?.fa, t?.fb, t?.fc, t?.fway, t?.fmost, t?.ft, flat, t != null ? flats : 0,
                rims ? t.rimAt : null, rims ? t.rimNode : null, rims ? t.rimRest : null, turn, unitOn, t != null ? t.whole : 0, out int did);
            if (t != null) passes = did;
            return worst;
        }

        /// <summary>What was pulled is pulled as a sheet: point by point it left small torn-looking kinks (bright splinters along the lip over the
        /// third brake lamp, at 20 mph already). The pull is evened out over the neighbours, and beside a hard piece so is the whole way, from
        /// where the piece went to where the panel is.</summary>
        void Calm(CrashTaut t)
        {
            CrashFast.Calm(act, lines, t.a, t.b, t.most, U, U0, M, mass, give, t.beside, M.Length);
        }

        /// <summary>THE LAST STROKES: a node carries points up to an inch apart, and what is between two nodes gets all that they disagree about. So
        /// at the end the points themselves settle, line by line (the errors are an inch long, so a few rounds do; the hard pieces stand).</summary>
        public static int Rounds = 12;
        public void Finish(CrashSource s, Vector3[] x, bool[] moved)
        {
            var t = s.taut; Settle(t, x, moved, Rounds);
            for (int k = 0; k < Unfold && LieDown(s, x, moved) > 0; k++) Settle(t, x, moved, 16);
            // (what lies on its face all the same is seen from behind: that side is paint there, CrashWork)
            var R = s.wpos; if (over.Length < R.Length) over = new bool[R.Length]; else Array.Clear(over, 0, over.Length);
            CrashFast.Turned(s.tris, s.weld, s.dark, t.unitOf, R, x, moved, over, false, out _);
        }
        public static int Unfold = 1; public int turned;
        /// <summary>Per place: a triangle of the skin there lies on its face.</summary>
        public bool[] over = Array.Empty<bool>();

        /// <summary>WHAT TURNED OVER LIES DOWN AGAIN (12-29): at the sharpest folds a few triangles of the skin came to lie on their face, and one
        /// saw the black underside of the bumper through the paint, a piece as big as a hand beside the lamp. Their points take the way that
        /// the points round them went.</summary>
        int LieDown(CrashSource s, Vector3[] x, bool[] moved)
        {
            var T = s.tris; var W = s.weld; var R = s.wpos; var U1 = s.taut.unitOf; var t = s.taut; int N = R.Length;
            if (hot == null || hot.Length < N) { hot = new bool[N]; way0 = new Vector3[N]; ways = new int[N]; } else Array.Clear(hot, 0, N);
            turned = CrashFast.Turned(T, W, s.dark, U1, R, x, moved, hot, true, out bool any);
            if (!any) return 0;
            for (int pass = 0; pass < 4; pass++)
            {
                for (int e = 0; e < t.pa.Length; e++) { if (hot[t.pa[e]]) { way0[t.pa[e]] = Vector3.zero; ways[t.pa[e]] = 0; } if (hot[t.pb[e]]) { way0[t.pb[e]] = Vector3.zero; ways[t.pb[e]] = 0; } }
                for (int e = 0; e < t.pa.Length; e++)
                {
                    int a = t.pa[e], b = t.pb[e]; if (!hot[a] && !hot[b]) continue;
                    if (hot[a]) { way0[a] += x[b] - R[b]; ways[a]++; } if (hot[b]) { way0[b] += x[a] - R[a]; ways[b]++; }
                }
                for (int i = 0; i < N; i++) if (hot[i] && ways[i] > 0) { x[i] = R[i] + way0[i] / ways[i]; moved[i] = true; }
            }
            return turned;
        }
        bool[] hot; Vector3[] way0; int[] ways;

        /// <summary>The folds of a hood have been laid straight (CrashWork.Straight): they stay, and what is beside them on that sheet settles once more.</summary>
        public void Beside(CrashSource s, Vector3[] x, bool[] moved, System.Collections.Generic.List<int> held)
        {
            var U1 = s.taut.unitOf; if (hold.Length < U1.Length) hold = new int[U1.Length];
            Array.Copy(U1, hold, U1.Length); foreach (int i in held) hold[i] = 0;
            Settle(s.taut, x, moved, Rounds, s.part);
        }
        int[] hold = Array.Empty<int>();
        void Settle(CrashTaut t, Vector3[] x, bool[] moved, int rounds, byte[] hood = null)
        {
            if (pact.Length < t.pa.Length) pact = new int[t.pa.Length]; if (qact.Length < t.qa.Length) qact = new int[t.qa.Length];
            int m = 0, n = 0; var U1 = t.unitOf;
            // (a lamp's bowl is driven back on its own: the neck that holds it in the model is no sheet, CrashSource.Neck)
            bool Bowl(int i) => U1[i] >= 0 && U1[i] < t.bowl.Length && t.bowl[U1[i]];
            if (hood != null)
            {
                for (int e = 0; e < t.pa.Length; e++) if ((hood[t.pa[e]] & hood[t.pb[e]] & 1) != 0 && (moved[t.pa[e]] || moved[t.pb[e]])) pact[m++] = e;
                for (int e = 0; e < t.qa.Length; e++) if ((hood[t.qa[e]] & hood[t.qb[e]] & hood[t.qc[e]] & 1) != 0 && moved[t.qa[e]]) qact[n++] = e;
            }
            else for (int e = 0; e < t.pa.Length; e++) if ((moved[t.pa[e]] || moved[t.pb[e]]) && Bowl(t.pa[e]) == Bowl(t.pb[e])) pact[m++] = e;
            if (hood == null) for (int e = 0; e < t.qa.Length; e++) if ((moved[t.qa[e]] || moved[t.qb[e]] || moved[t.qc[e]]) && !Bowl(t.qa[e]) && !Bowl(t.qb[e]) && !Bowl(t.qc[e])) qact[n++] = e;
            var most = t.pmost;
            if (slid != null)
            {
                // (what was put onto a fold stands for another place of the steel: its lines are as long as they are from there)
                if (pmost1.Length != most.Length) pmost1 = new float[most.Length];
                Array.Copy(most, pmost1, most.Length); most = pmost1;
                for (int j = 0; j < m; j++)
                {
                    int e = pact[j], a = t.pa[e], b = t.pb[e]; Vector3 d = slid[b] - slid[a]; if (d == Vector3.zero) continue;
                    Vector3 r = steel[b] - steel[a]; most[e] = t.pmost[e] * (r + d).magnitude / Mathf.Max(r.magnitude, 1e-4f) + 0.0005f;
                }
                int left = 0;
                for (int j = 0; j < n; j++) { int e = qact[j]; if (slid[t.qa[e]] == Vector3.zero && slid[t.qb[e]] == Vector3.zero && slid[t.qc[e]] == Vector3.zero) qact[left++] = e; }
                n = left;
            }
            CrashFast.Settle(pact, m, qact, n, t.pa, t.pb, most, t.qa, t.qb, t.qc, t.qmost, t.qt, hood != null ? hold : U1, x, moved, rounds);
        }
        int[] pact = Array.Empty<int>(), qact = Array.Empty<int>(); float[] pmost1 = Array.Empty<float>();
        /// <summary>How far each place was moved along its sheet onto a fold (<see cref="CrashWork.slid"/>), and where it was; null: none was.</summary>
        public Vector3[] slid, steel;

        /// <summary>How the sheet turned at each node: what its lines to its neighbours did, as one turn.</summary>
        void Turns(CrashTaut t)
        {
            int N = t.nodes; if (way.Length != N) { way = new Quaternion[N]; T0 = new Vector3[N]; T1 = new Vector3[N]; T2 = new Vector3[N]; }
            Array.Clear(T0, 0, N); Array.Clear(T1, 0, N); Array.Clear(T2, 0, N); Array.Clear(mass, 0, N);
            CrashFast.Turns(act, lines, t.a, t.b, t.count, t.way, U, T0, T1, T2, mass);
            for (int k = 0; k < N; k++) { way[k] = Quaternion.identity; if (t.count[k] > 1 && mass[k] > 0f && U[k].sqrMagnitude > 1e-8f) Spin(T0[k], T1[k], T2[k], mass[k], ref way[k], 6); }
        }
        Quaternion[] way = Array.Empty<Quaternion>(); Vector3[] T0, T1, T2;

        const float TipMost = 0.05f;      // (the sine of half the angle: 6 degrees)
        void Middle(Vector3[] R, CrashTaut t, int u, out Vector3 c0, out Vector3 c)
        {
            var l = t.rim[u]; c0 = c = Vector3.zero;
            for (int k = 0; k < l.Length; k++) { c0 += R[l[k]]; c += U[t.nodeOf[l[k]]]; }
            c0 /= l.Length; c = c0 + c / l.Length;
        }

        /// <summary>The rim of a hard piece as it was made, laid where its points went: their middle, turned as they turned.</summary>
        void Rigid(Vector3[] R, CrashTaut t, int u, int steps)
        {
            var l = t.rim[u]; if (l.Length == 0) return;
            Middle(R, t, u, out Vector3 c0, out Vector3 c);
            Vector3 a0 = Vector3.zero, a1 = Vector3.zero, a2 = Vector3.zero; float s0 = 0f;
            for (int k = 0; k < l.Length; k++)
            {
                Vector3 r = R[l[k]] - c0, p = R[l[k]] + U[t.nodeOf[l[k]]] - c; s0 += r.sqrMagnitude;
                a0 += p * r.x; a1 += p * r.y; a2 += p * r.z;
            }
            Spin(a0, a1, a2, s0, ref turn[u], steps);
            // (an exhaust hangs on rubbers along its whole length: it is shoved, it hardly tips)
            if (u >= t.whole) { var q = turn[u]; float v = Mathf.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z); if (v > TipMost) { float k = TipMost / v; turn[u] = new Quaternion(q.x * k, q.y * k, q.z * k, Mathf.Sqrt(1f - TipMost * TipMost) * (q.w < 0f ? -1f : 1f)); } }
            // (a lamp that goes round the corner lies flat against a wall, and stiff as it is its outer end stood out beyond the wing like a beak,
            // 12-29: then it goes in between the grille and the wing instead)
            if (Slim < 9f && u < t.whole)
            {
                float was = 0f, now = 0f, side = Mathf.Sign(c0.x);
                for (int k = 0; k < l.Length; k++) { was = Mathf.Max(was, R[l[k]].x * side); now = Mathf.Max(now, (c + turn[u] * (R[l[k]] - c0)).x * side); }
                if (now > was + Slim) c.x -= side * (now - was - Slim);
            }
            for (int k = 0; k < l.Length; k++) U[t.nodeOf[l[k]]] = c + turn[u] * (R[l[k]] - c0) - R[l[k]];
        }
        /// <summary>How far a hard piece may come to stand outside where it was made (a blow on the nose); 9: no limit.</summary>
        public float Slim = 9f;

        /// <summary>...and the metal's pull brings it out again: then the whole corner round it goes in with it, less and less over a foot (the lamp alone
        /// was sheared against the fog lamp under it), 12-29.</summary>
        void InWith(Vector3[] R, CrashTaut t, int u)
        {
            var l = t.rim[u]; if (l.Length == 0) return;
            Vector3 lo = Vector3.one * 9f, hi = -lo; float now = 0f;
            for (int k = 0; k < l.Length; k++) { lo = Vector3.Min(lo, R[l[k]]); hi = Vector3.Max(hi, R[l[k]]); }
            float side = Mathf.Sign(lo.x + hi.x), was = Mathf.Max(hi.x * side, lo.x * side);
            for (int k = 0; k < l.Length; k++) now = Mathf.Max(now, (R[l[k]] + U[t.nodeOf[l[k]]]).x * side);
            float over = now - was - Slim; if (over < 0.002f) return;
            float Way(Vector3 p) { float d = Vector3.Distance(p, Vector3.Max(lo, Vector3.Min(hi, p))); return d < CornerM ? over * (1f - Mathf.SmoothStep(0f, 1f, d / CornerM)) : 0f; }
            for (int k = 0; k < t.nodes; k++) if (t.at[k].x * side > 0f && U[k] != Vector3.zero) U[k].x -= side * Way(t.at[k]);
            for (int v = 0; v < t.unit.Length; v++)
            {
                var r = t.rim[v]; if (r.Length == 0) continue;
                Vector3 mid = Vector3.zero; for (int k = 0; k < r.Length; k++) mid += R[r[k]]; mid /= r.Length;
                if (mid.x * side <= 0f || !unitOn[v]) continue;
                float w = Way(mid); for (int k = 0; k < r.Length; k++) if (U[t.nodeOf[r[k]]] != Vector3.zero) U[t.nodeOf[r[k]]].x += side * (Way(t.at[t.nodeOf[r[k]]]) - w);      // (a hard piece all of one way)
            }
        }
        const float CornerM = 0.30f;

        /// <summary>The turn nearest to a spread of points (its three columns), a few steps from the one before.</summary>
        static void Spin(Vector3 a0, Vector3 a1, Vector3 a2, float s0, ref Quaternion q, int steps)
        {
            float ww = 1e-9f + 1e-6f * s0;
            for (int i = 0; i < steps; i++)
            {
                Vector3 r0 = q * Vector3.right, r1 = q * Vector3.up, r2 = q * Vector3.forward;
                Vector3 om = Vector3.Cross(r0, a0) + Vector3.Cross(r1, a1) + Vector3.Cross(r2, a2);
                om /= Mathf.Abs(Vector3.Dot(r0, a0) + Vector3.Dot(r1, a1) + Vector3.Dot(r2, a2)) + ww;
                float w = om.magnitude; if (w < 1e-5f) break;
                if (w > 1.2f) { om *= 1.2f / w; w = 1.2f; }
                float sn = Mathf.Sin(0.5f * w) / w; var d = new Quaternion(om.x * sn, om.y * sn, om.z * sn, Mathf.Cos(0.5f * w));
                q = d * q; float len = Mathf.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w); q = new Quaternion(q.x / len, q.y / len, q.z / len, q.w / len);
            }
        }

        /// <summary>How far the blows would have bent a piece out of its shape, a part of its size.</summary>
        static float Strain(Vector3[] R, Vector3[] x, int[] l)
        {
            Vector3 c0 = Vector3.zero, c = Vector3.zero;
            for (int k = 0; k < l.Length; k++) { c0 += R[l[k]]; c += x[l[k]]; }
            c0 /= l.Length; c /= l.Length;
            Vector3 a0 = Vector3.zero, a1 = Vector3.zero, a2 = Vector3.zero; float s0 = 0f;
            for (int k = 0; k < l.Length; k++) { Vector3 r = R[l[k]] - c0, p = x[l[k]] - c; s0 += r.sqrMagnitude; a0 += p * r.x; a1 += p * r.y; a2 += p * r.z; }
            var q = Quaternion.identity; Spin(a0, a1, a2, s0, ref q, 12);
            float off = 0f; for (int k = 0; k < l.Length; k++) off += (x[l[k]] - c - q * (R[l[k]] - c0)).sqrMagnitude;
            return Mathf.Sqrt(off / Mathf.Max(1e-9f, s0));
        }
    }
}
