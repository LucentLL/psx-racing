using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using PSXRacing;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// STEEL FOLDS, IT DOES NOT GROW, AND A LAMP DOES NOT BEND (owner, 12-28, PC146). The one check over all shells:
    /// PSX_CB_STRETCH=1 with CrashBench.Capture strikes every car at 20, 35, 45 and 55 mph from the front, the side, the rear
    /// and three corners, the game's own way, and writes the largest stretch of any lamp triangle and of any metal triangle one
    /// can see. PSX_CB_CARS=all takes every shell with a sheet. PSX_CRASH_TAUT=0 shows the old way (and must fail).
    /// Without it, the cases k20, k35, k45 (a car into the right rear corner) and own (PSX_CB_ROW: a saved car, all its dents)
    /// are drawn twice, "old" beside "new".
    /// </summary>
    public static partial class CrashBench
    {
        /// <summary>What fails: a lamp's triangle longer than this; metal that is a hand's breadth and more over this.</summary>
        const float LampMost = 1.03f, MetalMost = 1.5f, MetalMostCm2 = 60f;

        internal static IEnumerable<string> StretchCars(string named) => named != "all" ? named.Split(',')
            : Directory.GetFiles(Path.Combine(Application.dataPath, "PSXRacing/Resources/CarMatMask"), "*mask.png").Select(f => Path.GetFileNameWithoutExtension(f)).Select(f => f.Substring(0, f.LastIndexOf('_'))).Distinct().OrderBy(f => f);

        static readonly string[] From = { "front", "side", "rear", "front corner", "rear corner", "side at the rear wheel" };
        static Case Blow(DamageModel.Shell sh, int from, float mph)
        {
            // (into a wall by its own speed; another car takes near half of it)
            Vector3 h = sh.half; float v = mph * 0.44704f, low = -0.15f * h.y, by = 0.55f * v;
            var c = new Case { id = "x", word = From[from] + " at " + mph.ToString("0") + " mph" };
            switch (from)
            {
                case 0: c.p = new Vector3(0f, low, h.z); c.d = Vector3.back; c.a = 0.95f; c.b = 0.46f; c.dv = v; break;
                case 1: c.p = new Vector3(-h.x, -0.3f * h.y, 0.05f * h.z); c.d = new Vector3(1f, 0f, -0.1f); c.a = 0.8f; c.b = 0.3f; c.dv = by; break;
                case 2: c.p = new Vector3(0f, low, -h.z); c.d = Vector3.forward; c.a = 0.95f; c.b = 0.46f; c.dv = by; break;
                case 3: c.p = new Vector3(-0.7f * h.x, low, h.z); c.d = new Vector3(0.45f, 0f, -0.89f); c.a = 0.36f; c.b = 0.4f; c.dv = v; break;
                case 4: c.p = new Vector3(0.7f * h.x, low, -h.z); c.d = new Vector3(-0.45f, 0f, 0.89f); c.a = 0.36f; c.b = 0.4f; c.dv = by; break;
                default: c.p = new Vector3(h.x, -0.2f * h.y, -0.75f * h.z); c.d = new Vector3(-0.94f, 0f, 0.34f); c.a = 0.5f; c.b = 0.33f; c.dv = by; break;
            }
            return c;
        }

        /// <summary>The largest stretch of a triangle, whole against bent.</summary>
        static float Longer(Vector3 a, Vector3 b, Vector3 c, Vector3 A, Vector3 B, Vector3 C)
        {
            Vector3 u = b - a, v = c - a; float l = u.magnitude; if (l < 1e-6f) return 1f;
            Vector3 e = u / l; float vx = Vector3.Dot(v, e), vy = (v - e * vx).magnitude; if (vy < 1e-6f) return 1f;
            Vector3 fx = (B - A) / l, fy = (C - A - fx * vx) / vy; float p = Vector3.Dot(fx, fx), q = Vector3.Dot(fy, fy), r = Vector3.Dot(fx, fy);
            return Mathf.Sqrt((p + q) * 0.5f + Mathf.Sqrt((p - q) * (p - q) * 0.25f + r * r));
        }

        /// <summary>Which triangles one can see from outside: depth maps from sixteen sides, one from above, none from below.</summary>
        static bool[] Seen(CrashSource s)
        {
            const int N = 420; const float G = 0.013f; var P = s.wpos; var T = s.tris; var W = s.weld;
            var seen = new bool[T.Length / 3]; var z = new float[N * N]; var id = new int[N * N]; Vector3 c0 = s.bounds.center;
            for (int k = 0; k < 17; k++)
            {
                float el = (k == 16 ? 89f : k < 8 ? 3f : 35f) * Mathf.Deg2Rad, az = (k * 45f + (k < 8 ? 0f : 22.5f)) * Mathf.Deg2Rad;
                Vector3 d = new Vector3(Mathf.Cos(el) * Mathf.Sin(az), Mathf.Sin(el), Mathf.Cos(el) * Mathf.Cos(az)), u = Vector3.Cross(Vector3.up, d).normalized, v = Vector3.Cross(d, u);
                for (int i = 0; i < z.Length; i++) { z[i] = float.MinValue; id[i] = -1; }
                for (int i = 0; i + 2 < T.Length; i += 3)
                {
                    Vector3 A = P[W[T[i]]] - c0, B = P[W[T[i + 1]]] - c0, C = P[W[T[i + 2]]] - c0;
                    float ax = Vector3.Dot(A, u) / G + N / 2, ay = Vector3.Dot(A, v) / G + N / 2, bx = Vector3.Dot(B, u) / G + N / 2, by = Vector3.Dot(B, v) / G + N / 2, cx = Vector3.Dot(C, u) / G + N / 2, cy = Vector3.Dot(C, v) / G + N / 2;
                    float ar = (bx - ax) * (cy - ay) - (cx - ax) * (by - ay); if (Mathf.Abs(ar) < 1e-6f) continue;
                    float zA = Vector3.Dot(A, d), zB = Vector3.Dot(B, d), zC = Vector3.Dot(C, d);
                    int x0 = Mathf.Max(0, Mathf.CeilToInt(Mathf.Min(ax, Mathf.Min(bx, cx)) - 0.5f)), x1 = Mathf.Min(N - 1, Mathf.FloorToInt(Mathf.Max(ax, Mathf.Max(bx, cx)) - 0.5f));
                    int y0 = Mathf.Max(0, Mathf.CeilToInt(Mathf.Min(ay, Mathf.Min(by, cy)) - 0.5f)), y1 = Mathf.Min(N - 1, Mathf.FloorToInt(Mathf.Max(ay, Mathf.Max(by, cy)) - 0.5f));
                    for (int y = y0; y <= y1; y++)
                        for (int x = x0; x <= x1; x++)
                        {
                            float px = x + 0.5f - ax, py = y + 0.5f - ay, w1 = (px * (cy - ay) - (cx - ax) * py) / ar, w2 = ((bx - ax) * py - px * (by - ay)) / ar;
                            if (w1 < 0f || w2 < 0f || w1 + w2 > 1f) continue;
                            float q = zA + (zB - zA) * w1 + (zC - zA) * w2; int o = y * N + x; if (q > z[o]) { z[o] = q; id[o] = i; }
                        }
                }
                foreach (int i in id) if (i >= 0) seen[i / 3] = true;
            }
            return seen;
        }

        static float worstLamp, worstMetal; static string worstLampAt, worstMetalAt; static int stretchFails, stretchCars, stretchNone;
        static void StretchOf(string key, CarBody body, LifeState st, OwnedCar owned, DamageModel.Shell sh, System.Action dress)
        {
            var sheet = CrashHard.For(key); bool[] seen = null; byte[] kind = null; stretchCars++;
            float carLamp = 1f, carMetal = 1f, carCm2 = 0f, carMs = 0f, carPull = 0f, carLampCm2 = 0f; string lampAt = "-", metalAt = "-"; int hits = 0;
            CrashSource of = null; var known = new Dictionary<CrashSource, (bool[] seen, byte[] kind)>();
            for (int from = 0; from < From.Length; from++)
                foreach (float mph in new[] { 20f, 35f, 45f, 55f })
                {
                    var c = Blow(sh, from, mph); int at = log.Length;
                    Wipe(owned); StrikeCase(st, owned, sh, c); log.Length = at;
                    dress();
                    var cb = body.bodyFilter.GetComponent<CrashBody>(); if (cb == null || !cb.Showing) continue;      // (only a side blow: the doors keep the shader's dent)
                    var s = cb.Source; var w = cb.Work; var T = s.tris; var W = s.weld; var R = s.wpos; hits++; carMs = Mathf.Max(carMs, (float)CrashBody.LastJobMs); carPull = Mathf.Max(carPull, (float)w.tautMs);
                    // (another blow can stand on another cut of the same car: its triangles are its own)
                    if (s != of) { of = s; if (known.TryGetValue(s, out var k0)) { seen = k0.seen; kind = k0.kind; } else seen = null; }
                    if (seen == null)
                    {
                        seen = Seen(s); kind = new byte[T.Length / 3]; float floor = s.bounds.min.y + 0.10f * s.bounds.size.y;
                        for (int i = 0; i < kind.Length; i++)
                        {
                            int a = T[3 * i], b = T[3 * i + 1], d = T[3 * i + 2]; Vector3 f = Vector3.Cross(R[W[b]] - R[W[a]], R[W[d]] - R[W[a]]);
                            Vector2 mid = (s.uv[a] + s.uv[b] + s.uv[d]) / 3f; kind[i] = sheet == null ? CrashHard.Metal : sheet.At(mid);
                            // (a lamp is what lights up, by the sheet's own light mask; a plate or a badge what the code took for one piece. The rest
                            // of that kind is liner, wheel well and pan: sheet)
                            int u = s.taut.unitOf[W[a]]; if (kind[i] == CrashHard.Piece && !sheet.Lit(mid) && (u < 0 || s.taut.unitOf[W[b]] != u || s.taut.unitOf[W[d]] != u)) kind[i] = CrashHard.Metal;
                            bool well = s.well != null && (s.well[W[a]] || s.well[W[b]] || s.well[W[d]]);
                            if (well || s.dark[a] != 0 || kind[i] == CrashHard.Piece && (f.y < -0.7f * f.magnitude || R[W[a]].y < floor)) kind[i] = 9;      // (the pan, the bowl under a pop-up lamp's lid, our own bay)
                        }
                        known[s] = (seen, kind);
                    }
                    float lamp = 1f, metal = 1f, over = 0f, lampCm2 = 0f; string where = "", spot = "";
                    for (int i = 0; i < kind.Length; i++)
                    {
                        if (!seen[i] || kind[i] == 9) continue;
                        int a = W[T[3 * i]], b = W[T[3 * i + 1]], d = W[T[3 * i + 2]]; Vector3 ma = w.Move(a), mb = w.Move(b), md = w.Move(d);
                        if (ma == mb && mb == md) continue;
                        float l = Longer(R[a], R[b], R[d], R[a] + ma, R[b] + mb, R[d] + md);
                        if (kind[i] == CrashHard.Piece)
                        {
                            if (l > LampMost) lampCm2 += 0.5e4f * Vector3.Cross(R[b] - R[a], R[d] - R[a]).magnitude;
                            if (l > lamp) { lamp = l; Vector3 q = (R[a] + R[b] + R[d]) / 3f; where = $"at {q.x:0.00} {q.y:0.00} {q.z:0.00}, pieces {s.taut.unitOf[a]} {s.taut.unitOf[b]} {s.taut.unitOf[d]}, stiff {s.stiff[s.wcomp[a]]}"; }
                        }
                        else if (kind[i] == CrashHard.Metal)
                        {
                            float ar = Vector3.Cross(R[b] - R[a], R[d] - R[a]).magnitude, side = Mathf.Max((R[b] - R[a]).magnitude, Mathf.Max((R[d] - R[b]).magnitude, (R[a] - R[d]).magnitude));
                            if (ar / side > 0.004f && l > metal) { metal = l; Vector3 q = (R[a] + R[b] + R[d]) / 3f; spot = $"at {q.x:0.00} {q.y:0.00} {q.z:0.00}, {ar * 0.5e4f:0.0} cm2, inside {s.inner != null && s.inner[s.wcomp[a]]}, sewn {s.parentOf[a] != -1 || s.parentOf[b] != -1 || s.parentOf[d] != -1}, stiff {s.stiff[s.wcomp[a]]}, pieces {s.taut.unitOf[a]} {s.taut.unitOf[b]} {s.taut.unitOf[d]}"; }      // (a sliver under 4 mm is no picture)
                            if (l > MetalMost && ar / side > 0.004f) over += 0.5e4f * ar;
                        }
                    }
                    if (lamp > carLamp) { carLamp = lamp; lampAt = c.word + ", " + where; }
                    carLampCm2 = Mathf.Max(carLampCm2, lampCm2);
                    if (metal > carMetal) { carMetal = metal; metalAt = c.word + ", " + spot; }
                    carCm2 = Mathf.Max(carCm2, over);
                }
            Wipe(owned); dress();
            // (no hit bent this shell: nothing was measured, and that is not a pass)
            if (hits == 0) { stretchNone++; L($"NOT MEASURED {key}: no hit bent this shell ({body.bodyFilter.sharedMesh.vertexCount} vertices, mesh readable {body.bodyFilter.sharedMesh.isReadable})"); return; }
            bool bad = carLamp > LampMost || carCm2 > MetalMostCm2; if (bad) stretchFails++;
            if (carLamp > worstLamp) { worstLamp = carLamp; worstLampAt = key + ", " + lampAt; }
            if (carMetal > worstMetal) { worstMetal = carMetal; worstMetalAt = key + ", " + metalAt; }
            L($"{(bad ? "FAIL" : "ok  ")} {key}: lamp {carLamp:0.00} ({lampAt}; {carLampCm2:0.0} cm2 over {LampMost}), metal {carMetal:0.00} ({metalAt}), metal over {MetalMost} at most {carCm2:0} cm2, {hits} hits, longest {carMs:0} ms beside the game, of it the pull at most {carPull:0}");
        }

        static void StretchSum()
        {
            L($"{(coversLost > 0 ? "FAIL" : "ok  ")} CLEAR LAMP COVERS after a hit in front and a hood that springs open: {coversHeld} cars keep the bent ones, {coversLost} do not");
            L($"{(stretchFails > 0 || stretchCars == stretchNone ? "FAIL" : "ok  ")} STRETCH, {stretchCars - stretchNone} of {stretchCars} shells measured ({stretchNone} NOT), taut {CrashWork.TautOn}: {stretchFails} fail; the longest lamp triangle {worstLamp:0.00} times ({worstLampAt}), the longest metal one {worstMetal:0.00} times ({worstMetalAt})");
        }

        /// <summary>What one hit costs, the old way and the new in turns (the job runs beside the game, never in its frame), and once per model.</summary>
        static void Times(MeshFilter mf, CarModelDef def, Matrix4x4 toBox, List<Dent> dents, string word)
        {
            // (each turn the whole way of a first hit on this car: the job beside the game, then what the main thread does, in its steps)
            bool was = CrashWork.TautOn, tear = CrashShape.Tear; var job = new[] { new List<double>(), new List<double>() }; var send = new[] { new List<double>(), new List<double>() }; var step = new[] { new List<double>(), new List<double>() };
            var pull = new List<double>(); var points = new int[2]; double Mid(List<double> l) { l.Sort(); return l[l.Count / 2]; }
            for (int i = 0; i < 26; i++)
            {
                int k = i & 1; CrashWork.TautOn = CrashShape.Tear = k == 1; CrashBody.Recut();
                CrashBody.Apply(mf, toBox, dents, true, true, def);
                var cb = mf.GetComponent<CrashBody>(); points[k] = cb.Source.VertexCount; if (i < 4) continue;
                var st = CrashBody.LastSteps; int lots = Mathf.CeilToInt(points[k] / 16384f);
                job[k].Add(CrashBody.LastJobMs); send[k].Add(CrashBody.LastSendMs); step[k].Add(System.Math.Max(System.Math.Max(st[0], st[1] / lots), System.Math.Max(st[2], st[3]))); if (k == 1) pull.Add(cb.Work.tautMs);
            }
            CrashWork.TautOn = was; CrashShape.Tear = tear; CrashBody.Recut(); CrashBody.Apply(mf, toBox, dents, true, true, def);
            L($"    COST {word}, middle of 11 each in turns: beside the game old {Mid(job[0]):0.0} ms, new {Mid(job[1]):0.0} (the pull {Mid(pull):0.0}); main thread, all steps of one hit old {Mid(send[0]):0.00} ms, new {Mid(send[1]):0.00}; its longest single step old {Mid(step[0]):0.00}, new {Mid(step[1]):0.00} (a frame takes about {CrashBody.FrameMs:0.00}); points {points[0]} and {points[1]}");
        }

        static int coversHeld, coversLost;
        /// <summary>12-28 (ENGINES): beside the left lamp of a car struck in front a clear cover hung in the air. A hood that springs open dresses the
        /// body anew, and the covers went back to where the model has them.</summary>
        static void Covers(string key, CarBody body, CarModelDef def, LifeState st, OwnedCar owned, DamageModel.Shell sh, System.Action dress)
        {
            if (CarCovers.For(def, def.bodyMesh) == null) return;
            int at = log.Length; Wipe(owned); StrikeCase(st, owned, sh, Cases(sh).First(c => c.id == "r45")); log.Length = at; dress();
            var cb = body.bodyFilter.GetComponent<CrashBody>(); if (cb == null || !cb.Showing) return;
            CarCovers.Dress(body.bodyFilter, def);
            var t = body.bodyFilter.transform.Find(CarCovers.ChildName); var worn = t != null ? t.GetComponent<MeshFilter>().sharedMesh : null;
            bool held = worn != null && CrashBody.Rest(worn) != worn;
            if (held) coversHeld++; else { coversLost++; L($"FAIL {key}: struck in front, dressed again, its clear lamp covers are back at the straight car's place"); }
            Wipe(owned); dress();
        }

        /// <summary>All the dents of a car out of a save (PSX_CB_ROW), standing or not.</summary>
        static List<Dent> RowDents()
        {
            var l = new List<Dent>(); string f = Env("PSX_CB_ROW", ""); if (!File.Exists(f)) return l;
            var car = JsonUtility.FromJson<OwnedCar>(File.ReadAllText(f)); foreach (var e in car.history) if (e.dents != null) l.AddRange(e.dents);
            return l;
        }
    }
}
