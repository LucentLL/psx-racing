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
        internal static IEnumerable<string> StretchCars(string named) => named == "rows" ? Rows().Keys : named != "all" ? named.Split(',')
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

        static float worstLamp, worstMetal, worstStrip; static string worstLampAt, worstMetalAt, worstStripAt; static int stretchFails, stretchCars, stretchNone;
        static void StretchOf(string key, CarBody body, LifeState st, OwnedCar owned, DamageModel.Shell sh, System.Action dress, System.Action<string, string> picture = null)
        {
            Case stripOf = default; Vector3 stripMid = Vector3.zero;
            bool[] seen = null; byte[] kind = null; stretchCars++; var worst = new CrashStretch.Found(); string lampAt = "-", metalAt = "-", stripAt = "-"; float carMs = 0f, carPull = 0f; int hits = 0, long2 = 0;
            CrashSource of = null; var known = new Dictionary<CrashSource, (bool[] seen, byte[] kind)>();
            for (int from = 0; from < From.Length; from++)
                foreach (float mph in new[] { 20f, 35f, 45f, 55f })
                {
                    var c = Blow(sh, from, mph); int at = log.Length;
                    Wipe(owned); StrikeCase(st, owned, sh, c); log.Length = at;
                    dress();
                    var cb = body.bodyFilter.GetComponent<CrashBody>(); if (cb == null || !cb.Showing) continue;      // (only a side blow: the doors keep the shader's dent)
                    var s = cb.Source; hits++; carMs = Mathf.Max(carMs, (float)CrashBody.LastJobMs); carPull = Mathf.Max(carPull, (float)cb.Work.tautMs);
                    // (another blow can stand on another cut of the same car: its triangles are its own)
                    if (s != of) { of = s; if (!known.TryGetValue(s, out var k0)) known[s] = k0 = (CrashStretch.Seen(s, s.wpos), CrashStretch.Kinds(s)); seen = k0.seen; kind = k0.kind; }
                    var o = CrashStretch.Of(s, cb.Work, seen, kind, worst.strip); if (o.strip > CrashStretch.StripMost) long2++;
                    if (o.lamp > worst.lamp) { worst.lamp = o.lamp; lampAt = c.word + ", " + o.lampAt; }
                    if (o.metal > worst.metal) { worst.metal = o.metal; metalAt = c.word + ", " + o.metalAt; }
                    if (o.strip > worst.strip) { worst.strip = o.strip; stripAt = c.word + ", " + o.stripAt; stripOf = c; stripMid = o.stripMid; }
                    worst.lampCm2 = Mathf.Max(worst.lampCm2, o.lampCm2); worst.metalCm2 = Mathf.Max(worst.metalCm2, o.metalCm2);
                }
            // PSX_CB_STRIPS=1: the longest strip of this shell, from three meters
            if (picture != null && worst.strip > CrashStretch.StripMost)
            {
                int at = log.Length;
                Wipe(owned); StrikeCase(st, owned, sh, stripOf); log.Length = at; dress();
                picture(key + "_strip", System.FormattableString.Invariant($"@{stripMid.x:0.00}_{stripMid.y:0.00}_{stripMid.z:0.00}"));
            }
            Wipe(owned); dress();
            // (no hit bent this shell: nothing was measured, and that is not a pass)
            if (hits == 0) { stretchNone++; L($"NOT MEASURED {key}: no hit bent this shell ({body.bodyFilter.sharedMesh.vertexCount} vertices, mesh readable {body.bodyFilter.sharedMesh.isReadable})"); return; }
            bool bad = worst.lamp > CrashStretch.LampMost || worst.strip > CrashStretch.StripMost; if (bad) stretchFails++;
            if (worst.lamp > worstLamp) { worstLamp = worst.lamp; worstLampAt = key + ", " + lampAt; }
            if (worst.metal > worstMetal) { worstMetal = worst.metal; worstMetalAt = key + ", " + metalAt; }
            if (worst.strip > worstStrip) { worstStrip = worst.strip; worstStripAt = key + ", " + stripAt; }
            L($"{(bad ? "FAIL" : "ok  ")} {key}: lamp {worst.lamp:0.00} ({lampAt}; {worst.lampCm2:0.0} cm2 over {CrashStretch.LampMost}), longest strip of metal over {CrashStretch.MetalMost} {worst.strip / 0.0254f:0.0} in ({stripAt}; over 2 in in {long2} of {hits} hits), metal {worst.metal:0.00} ({metalAt}), {worst.metalCm2:0} cm2 of it at most; longest {carMs:0} ms beside the game, of it the pull at most {carPull:0}");
        }

        static void StretchSum()
        {
            L($"{(coversLost > 0 ? "FAIL" : "ok  ")} CLEAR LAMP COVERS after a hit in front and a hood that springs open: {coversHeld} cars keep the bent ones, {coversLost} do not");
            L($"{(paneFails > 0 ? "FAIL" : "ok  ")} THE CLEAR GLASS OVER THE LAMPS after five hits: {paneHits} cars and hits looked at, on {paneFails} an edge of it grew by more than {PaneMostM * 100f:0} cm; worst {worstPane * 100f:0.0} cm, {worstPaneAt}");
            L($"{(stretchFails > 0 || stretchCars == stretchNone ? "FAIL" : "ok  ")} STRETCH, {stretchCars - stretchNone} of {stretchCars} shells measured ({stretchNone} NOT), taut {CrashWork.TautOn}: {stretchFails} fail; the longest lamp triangle {worstLamp:0.00} times ({worstLampAt}), the longest strip of metal over {CrashStretch.MetalMost} {worstStrip / 0.0254f:0.0} in ({worstStripAt}), the longest metal triangle {worstMetal:0.00} ({worstMetalAt})");
        }

        /// <summary>What one hit costs, the old way and the new in turns (the job runs beside the game, never in its frame), and once per model.</summary>
        static void Times(MeshFilter mf, CarModelDef def, Matrix4x4 toBox, List<Dent> dents, string word)
        {
            // (each turn the whole way of a first hit on this car: the job beside the game, then what the main thread does, in its steps)
            bool rowOnly = Env("PSX_CB_OLD", "") == "row";      // (then "old" is today's game with the row FRONT HIT off, else PC147's)
            bool was = CrashWork.TautOn, tear = CrashShape.Tear, front = CrashShape.Front; var job = new[] { new List<double>(), new List<double>() }; var send = new[] { new List<double>(), new List<double>() }; var step = new[] { new List<double>(), new List<double>() };
            var part = new double[CrashWork.PartNames.Length]; for (int q = 0; q < part.Length; q++) part[q] = 1e9; double best = 1e9;
            var pull = new List<double>(); var points = new int[2]; double Mid(List<double> l) { l.Sort(); return l[l.Count / 2]; }
            for (int i = 0; i < 26; i++)
            {
                int k = i & 1; CrashShape.Front = k == 1; CrashWork.TautOn = CrashShape.Tear = k == 1 || rowOnly; CrashBody.Recut();
                CrashBody.Apply(mf, toBox, dents, true, true, def);
                var cb = mf.GetComponent<CrashBody>(); points[k] = cb.Source.VertexCount; if (i < 4) continue;
                var st = CrashBody.LastSteps; int lots = Mathf.CeilToInt(points[k] / 16384f);
                job[k].Add(CrashBody.LastJobMs); send[k].Add(CrashBody.LastSendMs); step[k].Add(System.Math.Max(System.Math.Max(st[0], st[1] / lots), System.Math.Max(st[2], st[3]))); if (k != 1) continue;
                pull.Add(cb.Work.tautMs); best = System.Math.Min(best, CrashBody.LastJobMs); for (int q = 0; q < part.Length; q++) part[q] = System.Math.Min(part[q], cb.Work.parts[q]);
            }
            CrashWork.TautOn = was; CrashShape.Tear = tear; CrashShape.Front = front; CrashBody.Recut(); CrashBody.Apply(mf, toBox, dents, true, true, def);
            L($"    PARTS {word}, the best of 11 ({UnityEditor.Compilation.CompilationPipeline.codeOptimization} code): the job {best:0.0} ms; " + string.Join(", ", CrashWork.PartNames.Select((n, q) => $"{n} {part[q]:0.0}")));
            L($"    COST {word}, middle of 11 each in turns{(rowOnly ? ", old = FRONT HIT off" : "")}: beside the game old {Mid(job[0]):0.0} ms, new {Mid(job[1]):0.0} (the pull {Mid(pull):0.0}); main thread, all steps of one hit old {Mid(send[0]):0.00} ms, new {Mid(send[1]):0.00}; its longest single step old {Mid(step[0]):0.00}, new {Mid(step[1]):0.00} (a frame takes about {CrashBody.FrameMs:0.00}); points {points[0]} and {points[1]}");
        }

        static int sameFails;
        /// <summary>The compiled loops against the plain ones (PSX_CB_SAME=1), and the compiled ones against themselves for the noise. Not equal to the last
        /// bit: Mono reckons floats in doubles and rounds when it stores them, Burst rounds each step. So: how far apart, and is it anything an eye finds.</summary>
        static void SameLoops(string key, CarBody body, CarModelDef def, LifeState st, OwnedCar owned, DamageModel.Shell sh, System.Action dress)
        {
            var mf = body.bodyFilter; bool was = CrashFast.On; int hits = 0, all = 0, other = 0; double[] ms = new double[2];
            var most = new float[2]; var tenth = new int[2]; var whole = new int[2]; var turned = new int[2]; var worst = new[] { "-", "-" };      // [0] compiled against plain, [1] compiled twice
            for (int from = 0; from < From.Length; from++)
                foreach (float mph in new[] { 20f, 45f })
                {
                    var c = Blow(sh, from, mph); int at = log.Length; Wipe(owned); StrikeCase(st, owned, sh, c); log.Length = at;
                    var P = new Vector3[4][]; var N = new Vector3[4][]; bool shown = true;
                    for (int turn = 0; turn < 4 && shown; turn++)
                    {
                        CrashFast.On = (turn & 1) == 0; CrashBody.Apply(mf, Matrix4x4.identity, null); dress();
                        var cb = mf.GetComponent<CrashBody>(); shown = cb != null && cb.Showing; if (!shown) break;
                        P[turn] = mf.sharedMesh.vertices; N[turn] = mf.sharedMesh.normals; if (turn > 1) ms[turn & 1] += CrashBody.LastJobMs;
                    }
                    if (!shown) continue;
                    hits++; all += P[0].Length; if (P[0].Length != P[1].Length) { other++; continue; }
                    for (int q = 0; q < 2; q++)
                    {
                        var R = P[q == 0 ? 3 : 0]; var S = N[q == 0 ? 3 : 0];
                        for (int i = 0; i < R.Length; i++)
                        {
                            float d = (P[2][i] - R[i]).magnitude * 1000f; if (!(d <= 0.1f)) tenth[q]++; if (!(d <= 1f)) whole[q]++; if (!(d <= most[q])) { most[q] = d; worst[q] = $"{c.word}, {i}, at {R[i].x:0.00} {R[i].y:0.00} {R[i].z:0.00}"; }
                            if (N[2][i].sqrMagnitude > 0.01f && Vector3.Angle(N[2][i], S[i]) > 5f) turned[q]++;
                        }
                    }
                }
            CrashFast.On = was; Wipe(owned); dress(); bool bad = hits == 0 || other > 0 || whole[0] > 0; if (bad) sameFails++;
            string Word(int q) => $"over 0.1 mm {tenth[q]}, over 1 mm {whole[q]}, the most {most[q]:0.000} mm ({worst[q]}), turned over 5 degrees {turned[q]}";
            L($"{(bad ? "FAIL" : "ok  ")} {key}: compiled loops in use {CrashFast.Compiled}; {hits} hits, {all} points, {other} hits with another number of points; compiled against plain: {Word(0)}; compiled twice: {Word(1)}; one hit {ms[0] / Mathf.Max(1, hits):0} ms compiled, {ms[1] / Mathf.Max(1, hits):0} plain");
        }

        static int coversHeld, coversLost;
        /// <summary>A pane is there or it is gone: half of one that went with a lamp in shards, or a corner that went up with the gate,
        /// hangs in the air as a pale shard (12-30).</summary>
        static int paneHits, paneFails; static float worstPane; static string worstPaneAt = "-"; const float PaneMostM = 0.06f;
        static void Pane(string key, string hit, Mesh worn)
        {
            var rest = worn != null ? CrashBody.Rest(worn) : null; if (rest == null || rest == worn) return;
            var a = rest.vertices; var b = worn.vertices; var t = rest.triangles; float most = 0f; paneHits++;
            for (int i = 0; i < t.Length; i++) { int p = t[i], q = t[i % 3 == 2 ? i - 2 : i + 1]; most = Mathf.Max(most, (b[p] - b[q]).magnitude - (a[p] - a[q]).magnitude); }
            if (most > worstPane) { worstPane = most; worstPaneAt = key + " " + hit; }
            if (most > PaneMostM) { paneFails++; L($"FAIL {key} {hit}: an edge of the clear glass over a lamp grew by {most * 100f:0} cm"); }
        }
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
            foreach (string id in new[] { "kf45", "kc45", "kc35", "k45", "k35" })
            {
                at = log.Length; Wipe(owned); StrikeCase(st, owned, sh, Cases(sh).First(c => c.id == id)); log.Length = at; dress();
                CarCovers.Dress(body.bodyFilter, def);
                t = body.bodyFilter.transform.Find(CarCovers.ChildName); Pane(key, id, t != null ? t.GetComponent<MeshFilter>().sharedMesh : null);
            }
            Wipe(owned); dress();
        }

        /// <summary>All the dents of a car out of a save, standing or not. PSX_CB_ROW: that car's file, or a folder with one file per car
        /// (then each shell takes its own, and PSX_CB_CARS=rows means those shells).</summary>
        static List<Dent> RowDents(string key)
        {
            var l = new List<Dent>(); string f = Env("PSX_CB_ROW", ""); if (Directory.Exists(f) && !Rows().TryGetValue(key, out f) || !File.Exists(f)) return l;
            var car = JsonUtility.FromJson<OwnedCar>(File.ReadAllText(f)); foreach (var e in car.history) if (e.dents != null) l.AddRange(e.dents);
            return l;
        }
        static Dictionary<string, string> Rows()
        {
            var o = new Dictionary<string, string>(); string d = Env("PSX_CB_ROW", ""); if (!Directory.Exists(d)) return o;
            foreach (var f in Directory.GetFiles(d, "*.json"))
            {
                var car = JsonUtility.FromJson<OwnedCar>(File.ReadAllText(f)); var spec = CarCatalog.Get(car.specId); string key = spec != null ? CarModelLibrary.KeyFor(spec) : null;
                if (key != null) { o[key] = f; L($"{car.displayName}: shell {key}"); }
            }
            return o;
        }
    }
}
