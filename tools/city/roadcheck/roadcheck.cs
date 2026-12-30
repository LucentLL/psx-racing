// Build: csc -o+ -out:roadcheck.exe roadcheck.cs (.NET Framework 4). Order: pick.py (which tiles) -> bake them offline -> roadcheck.exe -> report.py (street, race route, new against the last build).
// roadcheck.exe OUT.tsv LIST THREADS "NEW[;FALLBACK..]" OLD [AFFINITY hex] : every place of six kinds in one pass over the finished tiles (topmost surface, 12.5 cm):
//   step   pavement beside pavement at two heights, 2.5 cm and more over 25 cm with the slope taken off
//   drop   the land, walk or lot beside the pavement 7.6 cm and more lower
//   hole   no surface at all beside a road, curb or walk, 0.08 sq m and more
//   pit    concrete or grass up to 60 sq m, 3 cm and more under the road round it
//   island a raised piece alone in the road, 1.5 to 60 sq m;   chip  a smaller one, or one level with the road
using System; using System.IO; using System.IO.Compression; using System.Collections.Generic; using System.Globalization; using System.Threading; using System.Threading.Tasks; using System.Text;
static class P
{
    const int M = 32, N = 2048 + 2 * M; const float C = 0.125f; static float Least = 10f; static readonly CultureInfo IC = CultureInfo.InvariantCulture;
    sealed class Rd
    {
        Stream s; byte[] b = new byte[1 << 16]; int n, o; public Rd(Stream q) { s = q; }
        public int B() { if (o == n) { n = s.Read(b, 0, b.Length); o = 0; if (n <= 0) throw new EndOfStreamException(); } return b[o++]; }
        public void Get(byte[] d, int len) { int at = 0; while (at < len) { if (o == n) { n = s.Read(b, 0, b.Length); o = 0; if (n <= 0) throw new EndOfStreamException(); } int k = Math.Min(n - o, len - at); Buffer.BlockCopy(b, o, d, at, k); o += k; at += k; } }
        public void Skip(long len) { while (len > 0) { if (o == n) { n = s.Read(b, 0, b.Length); o = 0; if (n <= 0) throw new EndOfStreamException(); } int k = (int)Math.Min(n - o, len); o += k; len -= k; } }
        byte[] f = new byte[4]; public int I() { Get(f, 4); return BitConverter.ToInt32(f, 0); } public float F() { Get(f, 4); return BitConverter.ToSingle(f, 0); }
    }
    sealed class Tile { public List<float> t = new List<float>(); public List<byte> k = new List<byte>(); }   // k: 1 grass, 2 concrete, 3 road, 4 lot
    static Tile Load(string dir, int tx, int tz)
    {
        string p = Path.Combine(dir, "t" + tx + "_" + tz + ".bin"); if (!File.Exists(p)) return null; var T = new Tile(); var raw = new List<object[]>(); int[][] sl = new int[3][];
        using (var fs = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        {
            fs.Position = 16; using (var z = new DeflateStream(fs, CompressionMode.Decompress))
            {
                var r = new Rd(z); float ox = r.F(), oy = r.F(), oz = r.F();
                for (int m = 0; m < 14; m++)
                {
                    if (r.B() == 0) continue; bool want = m == 0 || m == 1 || m == 3 || m == 6 || m == 7;
                    int n = 0, s = 0; for (;;) { int c = r.B(); n |= (c & 127) << s; s += 7; if ((c & 128) == 0) break; } r.Skip(n); int nv = r.I(); bool u32 = r.B() != 0; float[] v = null;
                    if (want) { var b = new byte[12 * nv]; r.Get(b, b.Length); v = new float[3 * nv]; Buffer.BlockCopy(b, 0, v, 0, b.Length); } else r.Skip(12L * nv);
                    foreach (int sz in new[] { 12, 16, 4 }) if (r.B() != 0) r.Skip((long)sz * nv); for (int c = 0; c < 4; c++) { int dim = r.B(); r.Skip(4L * dim * nv); }
                    int ns = r.I();
                    for (int k = 0; k < ns; k++)
                    {
                        int ni = r.I(); int w = u32 ? 4 : 2; if (!want) { r.Skip((long)ni * w); continue; } var b = new byte[ni * w]; r.Get(b, b.Length); var t = new float[ni / 3 * 9]; int o = 0;
                        for (int i = 0; i + 2 < ni; i += 3) for (int q = 0; q < 3; q++) { int j = u32 ? BitConverter.ToInt32(b, 4 * (i + q)) : BitConverter.ToUInt16(b, 2 * (i + q)); t[o++] = v[3 * j] + ox; t[o++] = v[3 * j + 1] + oy; t[o++] = v[3 * j + 2] + oz; }
                        raw.Add(new object[] { m, k, t });
                    }
                    r.Skip(24);
                }
                for (int q = 0; q < 3; q++) { int n = r.I(); sl[q] = new int[Math.Max(0, n)]; for (int i = 0; i < n; i++) sl[q][i] = r.I(); }
            }
        }
        foreach (var o in raw)
        {
            int m = (int)o[0], k = (int)o[1]; var t = (float[])o[2]; byte c = 3; if (m >= 6) c = 9; else if (m == 3) c = 2; else if (m == 0) { int s = sl[0] != null && k < sl[0].Length ? sl[0][k] : 0; c = s == 0 || s == 99 || s == 100 ? (byte)1 : s < 12 || s == 96 ? (byte)2 : (byte)4; }
            T.t.AddRange(t); for (int i = 0; i < t.Length / 9; i++) T.k.Add(c);
        }
        return T;
    }
    static readonly Dictionary<string, Lazy<Tile>> Ca = new Dictionary<string, Lazy<Tile>>(); static readonly Queue<string> Qu = new Queue<string>();
    static Tile Get(string dir, int x, int z) { string k = dir + "|" + x + "|" + z; Lazy<Tile> l; lock (Ca) { if (!Ca.TryGetValue(k, out l)) { l = new Lazy<Tile>(() => Load(dir, x, z)); Ca[k] = l; Qu.Enqueue(k); if (Qu.Count > 420) Ca.Remove(Qu.Dequeue()); } } return l.Value; }
    static void Raster(Tile T, float x0, float z0, float[] H, byte[] K, bool[] BD)
    {
        var t = T.t;
        for (int i = 0, u = 0; i + 8 < t.Count; i += 9, u++)
        {
            float ax = (t[i] - x0) / C, ay = t[i + 1], az = (t[i + 2] - z0) / C, bx = (t[i + 3] - x0) / C, by = t[i + 4], bz = (t[i + 5] - z0) / C, cx = (t[i + 6] - x0) / C, cy = t[i + 7], cz = (t[i + 8] - z0) / C;
            float d = (bx - ax) * (cz - az) - (cx - ax) * (bz - az); if (Math.Abs(d) < 1e-6f) continue;
            int i0 = Math.Max(0, (int)Math.Ceiling(Math.Min(ax, Math.Min(bx, cx)) - .5f)), i1 = Math.Min(N - 1, (int)Math.Floor(Math.Max(ax, Math.Max(bx, cx)) - .5f)), j0 = Math.Max(0, (int)Math.Ceiling(Math.Min(az, Math.Min(bz, cz)) - .5f)), j1 = Math.Min(N - 1, (int)Math.Floor(Math.Max(az, Math.Max(bz, cz)) - .5f));
            for (int j = j0; j <= j1; j++) for (int g = i0; g <= i1; g++)
                {
                    float px = g + .5f - ax, pz = j + .5f - az, a = (px * (cz - az) - (cx - ax) * pz) / d, e = ((bx - ax) * pz - px * (bz - az)) / d; if (a < -1e-4f || e < -1e-4f || a + e > 1.0001f) continue;
                    float h = ay + a * (by - ay) + e * (cy - ay); int q = j * N + g; if (T.k[u] == 9) { BD[q] = true; continue; } if (float.IsNaN(H[q]) || h > H[q]) { H[q] = h; K[q] = T.k[u]; }
                }
        }
    }


    static string[] ND; static string OD;
    static Tile Any(string[] D, int x, int z) { foreach (var d in D) if (File.Exists(Path.Combine(d, "t" + x + "_" + z + ".bin"))) return Get(d, x, z); return null; }
    static bool Grid(string[] D, int tx, int tz, float x0, float z0, float[] H, byte[] K, bool[] BD)
    {
        bool any = false; for (int i = 0; i < N * N; i++) { H[i] = float.NaN; K[i] = 0; BD[i] = false; }
        for (int dx = -1; dx <= 1; dx++) for (int dz = -1; dz <= 1; dz++) { var T = Any(D, tx + dx, tz + dz); if (T != null) { Raster(T, x0, z0, H, K, BD); any = true; } } return any;
    }
    // the step over two cells, its slope taken off (road beside road); raw = with the slope
    static float Step(float[] H, byte[] K, int q, out float raw)
    {
        raw = 0; float best = 0; if (K[q] != 3) return 0;
        for (int d = 0; d < 2; d++)
        {
            int s = d == 0 ? 1 : N; if (K[q - s] != 3 || K[q + s] != 3) continue; float r = H[q + s] - H[q - s]; if (Math.Abs(r) < 0.02f || Math.Abs(r) > 0.8f) continue; float sb = float.NaN, sa = float.NaN;
            if (K[q - 3 * s] == 3 && K[q - 10 * s] == 3) sb = (H[q - 3 * s] - H[q - 10 * s]) / 7f; if (K[q + 3 * s] == 3 && K[q + 10 * s] == 3) sa = (H[q + 10 * s] - H[q + 3 * s]) / 7f;
            if (float.IsNaN(sb)) sb = sa; if (float.IsNaN(sa)) sa = sb; if (float.IsNaN(sb)) sb = sa = 0f; float sl = Math.Abs(sb) < Math.Abs(sa) ? sb : sa, k = Math.Abs(r - 2 * sl); if (k > best) { best = k; raw = Math.Abs(r); }
        }
        return best;
    }
    static float Drop(float[] H, byte[] K, int q, out float raw)
    {
        raw = 0; float best = 0;
        for (int d = 0; d < 2; d++)
        {
            int s = d == 0 ? 1 : N; byte a = K[q - s], b = K[q + s]; if (a == 0 || b == 0 || (a == 3) == (b == 3)) continue; float r = H[q + s] - H[q - s]; if (a == 3 ? r > 0 : r < 0) continue;   // (land over the road is a curb or a bank)
            if (Math.Abs(r) < 0.05f || Math.Abs(r) > 0.8f) continue;
            float sb = K[q - 3 * s] == a && K[q - 8 * s] == a ? (H[q - 3 * s] - H[q - 8 * s]) / 5f : 0f, sa = K[q + 3 * s] == b && K[q + 8 * s] == b ? (H[q + 8 * s] - H[q + 3 * s]) / 5f : 0f; float sl = r > 0 ? Math.Max(0f, Math.Max(sb, sa)) : Math.Min(0f, Math.Min(sb, sa)), k = r > 0 ? r - 2 * sl : -(r - 2 * sl); if (k > best) { best = k; raw = Math.Abs(r); }
        }
        return best;
    }
    delegate float Meas(float[] H, byte[] K, int q, out float raw);
    static int Main(string[] A)
    {
        var me = System.Diagnostics.Process.GetCurrentProcess(); me.PriorityClass = System.Diagnostics.ProcessPriorityClass.Idle; try { me.ProcessorAffinity = (IntPtr)Convert.ToInt64(A.Length > 5 ? A[5] : "FFF0", 16); } catch { }
        int th = int.Parse(A[2]); ND = A[3].Split(';'); OD = A[4]; foreach (var d in ND) if (!Directory.Exists(d)) { Console.WriteLine("no such folder: " + d); return 3; } if (!Directory.Exists(OD)) { Console.WriteLine("no such folder: " + OD); return 3; } var L = new List<int[]>(); foreach (var l in File.ReadAllText(A[1]).Split(new[] { ' ', '\n', '\r', '\t' }, StringSplitOptions.RemoveEmptyEntries)) { var q = l.Split(','); if (q.Length == 2) L.Add(new[] { int.Parse(q[0]), int.Parse(q[1]) }); }
        int miss = 0; foreach (var q in L) if (!File.Exists(Path.Combine(ND[0], "t" + q[0] + "_" + q[1] + ".bin"))) { if (miss++ < 5) Console.WriteLine("not in " + ND[0] + ": " + q[0] + "," + q[1]); }
        if (miss > 0) { Console.WriteLine(miss + " listed tiles were never baked: nothing checked (they would be read from the fallback city and look like the new state)"); return 4; }
        L.Sort((p, q) => { int u = p[0] / 4 != q[0] / 4 ? (p[0] / 4).CompareTo(q[0] / 4) : p[1] != q[1] ? p[1].CompareTo(q[1]) : p[0].CompareTo(q[0]); return u; }); var res = new List<KeyValuePair<double, string>>(); int done = 0; var olds = new[] { OD };
        Parallel.ForEach(L, new ParallelOptions { MaxDegreeOfParallelism = th }, t =>
        {
            int tx = t[0], tz = t[1]; float x0 = tx * 256f - M * C, z0 = tz * 256f - M * C; var H = new float[N * N]; var K = new byte[N * N]; var BD = new bool[N * N]; if (!Grid(ND, tx, tz, x0, z0, H, K, BD)) { Interlocked.Increment(ref done); return; }
            var H2 = new float[N * N]; var K2 = new byte[N * N]; var B2 = new bool[N * N]; Grid(olds, tx, tz, x0, z0, H2, K2, B2); var o = new List<KeyValuePair<double, string>>();
            Action<string, int, double, double, double, double, string, int[]> Out = (kind, at, h, len, wid, kink, was, ks) => o.Add(new KeyValuePair<double, string>(kink, string.Format(IC, "{0:0.0}\t{1:0.0}\t{2:0.00}\t{3}\t{4:0.0}\t{5:0.0}\t{6:0.0}\t{7}\t{8:0.0}\t{9}/{10}/{11}/{12}\t{13},{14}", x0 + (at % N + .5f) * C, z0 + (at / N + .5f) * C, float.IsNaN(H[at]) ? -999f : H[at], kind, h * 100, len, wid, was, kink * 100, ks[0], ks[1], ks[2], ks[3], tx, tz)));
            Func<int, bool> Mine = q => q % N >= M && q % N < N - M && q / N >= M && q / N < N - M;
            // 1, 2. what stands at two heights
            for (int kind = 0; kind < 2; kind++)
            {
                Meas F = kind == 0 ? (Meas)Step : Drop; float least = kind == 0 ? 0.0254f : 0.0762f; var S = new float[N * N]; float raw; for (int j = 11; j < N - 11; j++) for (int g = 11; g < N - 11; g++) { int q = j * N + g; float v = F(H, K, q, out raw); if (v >= least) S[q] = v; } var st = new Stack<int>();
                for (int q0 = 0; q0 < S.Length; q0++)
                {
                    if (S[q0] == 0) continue; int n = 0, g0 = N, g1 = 0, j0 = N, j1 = 0; float hi = 0; int qh = q0; st.Push(q0); float v0 = S[q0]; S[q0] = 0; hi = v0;
                    while (st.Count > 0) { int q = st.Pop(), g = q % N, j = q / N; n++; g0 = Math.Min(g0, g); g1 = Math.Max(g1, g); j0 = Math.Min(j0, j); j1 = Math.Max(j1, j); for (int e = -4; e <= 4; e++) for (int f = -4; f <= 4; f++) { int gg = g + f, jj = j + e; if (gg < 0 || jj < 0 || gg >= N || jj >= N) continue; int p = jj * N + gg; if (S[p] > 0) { if (S[p] > hi) { hi = S[p]; qh = p; } S[p] = 0; st.Push(p); } } }
                    double len = Math.Sqrt((g1 - g0) * (g1 - g0) + (j1 - j0) * (j1 - j0)) * C; if (len < 0.4 || !Mine(qh)) continue; F(H, K, qh, out raw); float was = 0, dum; bool had = false; for (int e = -8; e <= 8; e++) for (int f = -8; f <= 8; f++) { int gg = qh % N + f, jj = qh / N + e; if (gg < 11 || jj < 11 || gg >= N - 11 || jj >= N - 11) continue; int p = jj * N + gg; if (K2[p] != 0) had = true; was = Math.Max(was, F(H2, K2, p, out dum)); }
                    var ks = new int[4]; for (int e = -16; e <= 16; e++) for (int f = -16; f <= 16; f++) { int gg = qh % N + f, jj = qh / N + e; if (gg >= 0 && jj >= 0 && gg < N && jj < N && K[jj * N + gg] > 0) ks[Math.Min(3, K[jj * N + gg] - 1)]++; }
                    Out(kind == 0 ? "step" : "drop", qh, raw, len, Math.Max(C, n * C * C / Math.Max(len, C)), hi, had ? (was * 100).ToString("0.0", IC) : "-", ks);
                }
            }
            // 3 to 6. what lies by itself: no surface; concrete or grass with road round it. A jump of 6 cm inside such a piece parts it (the bed beside a raised nose), except for what stands up as a whole
            for (int kind = 0; kind < 3; kind++)
            {
                var seen = new bool[N * N];
                for (int j = 1; j < N - 1; j++) for (int g = 1; g < N - 1; g++)
                    {
                        int s = j * N + g; if (seen[s] || (kind == 0 ? K[s] != 0 || BD[s] : K[s] != 1 && K[s] != 2)) continue; var c = new List<int> { s }; seen[s] = true; bool edge = false, thick = false; int road = 0, land = 0, conc = 0, jump = 0, bld = 0; double dh = 0, dm = 0;
                        for (int h = 0; h < c.Count; h++)
                        {
                            int k = c[h], x = k % N, z = k / N; if (x < 1 || z < 1 || x >= N - 1 || z >= N - 1) { edge = true; continue; } int op = 0;
                            for (int w = 0; w < 4; w++)
                            {
                                int q = k + (w == 0 ? 1 : w == 1 ? -1 : w == 2 ? N : -N);
                                if (kind == 0) { if (BD[q]) { bld++; continue; } if (K[q] == 0) { op++; if (!seen[q]) { seen[q] = true; c.Add(q); } } else if (K[q] == 3) road++; else if (K[q] == 2) conc++; else land++; }
                                else if (K[q] == 1 || K[q] == 2) { op++; if (kind == 1 && Math.Abs(H[q] - H[k]) > .06f) jump++; else if (!seen[q]) { seen[q] = true; c.Add(q); } }
                                else if (K[q] == 3) { road++; double e = H[k] - H[q]; dh += e; if (Math.Abs(e) > Math.Abs(dm)) dm = e; } else land++;
                            }
                            if (op == 4) thick = true;
                        }
                        double a = c.Count * C * C; if (road + conc == 0) continue;
                        if (kind == 0 ? !thick || a < 0.08 || a > 2000 : edge || a < 0.1 || a > 60 || road < 6 * land || road == 0) continue; double mean = road > 0 ? dh / road : 0; if (kind == 1 && (road < .4 * (road + jump) || mean > -.03)) continue; if (kind == 2 && mean <= -.03) continue;
                        double sx = 0, sz = 0; int gx0 = N, gx1 = 0, gz0 = N, gz1 = 0, was = 0, had = 0; double wh = 0; int wn = 0; foreach (int k in c) { sx += k % N; sz += k / N; gx0 = Math.Min(gx0, k % N); gx1 = Math.Max(gx1, k % N); gz0 = Math.Min(gz0, k / N); gz1 = Math.Max(gz1, k / N); if (K2[k] != 0 || B2[k]) had++; if (kind == 0 ? K2[k] == 0 && !B2[k] : K2[k] == 3) was++; if (kind > 0 && K2[k] != 0) { wh += H2[k] - H[k]; wn++; } } sx /= c.Count; sz /= c.Count;
                        int b = c[0]; double bd = 1e9; foreach (int k in c) { double e = Math.Pow(k % N - sx, 2) + Math.Pow(k / N - sz, 2); if (e < bd) { bd = e; b = k; } } if (!Mine(b)) continue; double len = Math.Sqrt(Math.Pow(gx1 - gx0 + 1, 2) + Math.Pow(gz1 - gz0 + 1, 2)) * C;
                        // how it was: a hole: the share of it that was one; a piece: 0 where the road ran through, else the height it had
                        string w0 = kind == 0 ? (had == 0 && was == 0 ? "-" : (100.0 * was / c.Count).ToString("0", IC) + "%") : had == 0 ? "-" : was > .5 * c.Count ? "0" : (100 * (mean + (wn > 0 ? wh / wn : 0))).ToString("0.0", IC) + "*";
                        Out(kind == 0 ? "hole" : kind == 1 ? "pit" : a >= 1.5 && mean > .03 ? "island" : "chip", b, kind == 0 ? 0 : mean, len, a / Math.Max(len, C), kind == 0 ? Math.Sqrt(a) : Math.Abs(dm), w0, new[] { land, conc, road, bld });
                    }
            }
            lock (res) res.AddRange(o); int dn = Interlocked.Increment(ref done); if (dn % 500 == 0) Console.WriteLine(dn + " tiles");
        });
        res.Sort((p, q) => q.Key.CompareTo(p.Key)); using (var w = new StreamWriter(A[0])) { w.WriteLine("x\tz\ty\tkind\theight_cm\tlength_m\twidth_m\tpc143_cm\tkink_cm\tnear\ttile"); foreach (var r in res) w.WriteLine(r.Value); }
        var cnt = new SortedDictionary<string, int>(); foreach (var r in res) { string k = r.Value.Split('\t')[3]; int v; cnt.TryGetValue(k, out v); cnt[k] = v + 1; } var sb = new StringBuilder("DONE " + done + " tiles:"); foreach (var kv in cnt) sb.Append(" " + kv.Key + " " + kv.Value); Console.WriteLine(sb); return 0;
    }
}
