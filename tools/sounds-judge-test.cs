// The sound check's arithmetic (Assets/PSXRacing/Scripts/Dev/SoundsJudge.cs) tried without Unity: tools/sounds-judge-test.mjs compiles both and runs this.
using System; using System.Collections; using System.Collections.Generic; using System.Linq; using PSXRacing; using static PSXRacing.SoundsJudge;
static class Test
{
    static int bad;
    static void Is(bool ok, string what) { if (!ok) bad++; Console.WriteLine((ok ? "ok    " : "FAIL  ") + what); }
    static float[] Sine(double hz, double amp, int ch, int fs = 48000) { var x = new float[fs * 2 * ch]; for (int i = 0; i < fs * 2; i++) for (int c = 0; c < ch; c++) x[i * ch + c] = (float)(amp * Math.Sin(2 * Math.PI * hz * i / fs)); return x; }
    static float Sq(double lufs) => lufs <= -90 ? 0f : (float)Math.Pow(10, (lufs + 0.691) / 10);
    // engine, exhaust, screech, road, ground, wind
    static Row R(string what, string view, int w, bool now, double en, double ex, double sc, double ro, double gr, double wi)
    {
        var r = new Row { what = what, view = view, weight = w, now = now, kmh = 85, rpm = 5000, use = 1.1f };
        r.mean[(int)Part.Engine] = Sq(en); r.mean[(int)Part.Exhaust] = Sq(ex); r.mean[(int)Part.Screech] = Sq(sc); r.mean[(int)Part.Road] = Sq(ro); r.mean[(int)Part.Ground] = Sq(gr); r.mean[(int)Part.Wind] = Sq(wi);
        r.most[(int)Part.Screech] = Sq(sc + 2); return r;
    }
    static IEnumerator Inner(bool fails) { yield return 1; if (fails) throw new InvalidOperationException("on purpose"); yield return 2; }
    static IEnumerator Outer(bool fails, List<string> log) { log.Add("a"); yield return Inner(fails); log.Add("b"); yield return null; log.Add("c"); }

    static int Main(string[] a)
    {
        // BS.1770: a full-scale 997 Hz sine in one channel is -3.01 LKFS, in two 0.0
        float one = Lufs(Power(Sine(997, 1, 1), 1, 48000, 99)), two = Lufs(Power(Sine(997, 1, 2), 2, 48000, 99)); Is(Math.Abs(one + 3.01) < 0.05 && Math.Abs(two) < 0.05, $"a sine of 997 Hz: {one:0.00} and {two:0.00} (-3.01 and 0.00)");
        int cut = CutOf(1100f); double hz = 200 * Math.Pow(1.12, cut);
        float lo = Lufs(Power(Sine(200, 1, 1), 1, 48000, cut)) - Lufs(Power(Sine(200, 1, 1), 1, 48000, 99)), hi = Lufs(Power(Sine(hz * 4, 1, 1), 1, 48000, cut)) - Lufs(Power(Sine(hz * 4, 1, 1), 1, 48000, 99));
        Is(Math.Abs(hz - 1100) < 80 && Math.Abs(lo) < 1.2 && hi < -21 && hi > -28, $"the cabin's wall at 1,100 Hz (here {hz:0}): 200 Hz {lo:0.0} dB, two octaves above it {hi:0.0} dB (0 and -24)"); Is(CutOf(20000f) == 99 && CutOf(50f) == 0, "no wall, and the lowest");

        // the reckoned table (tools/sound-mix-report.mjs) as rows: what the run should find if the game does what was reckoned
        List<Row> Good()
        {
            var l = new List<Row>();
            foreach (var w in new[] { CornerGas, CornerLight }) { double e = w == CornerGas ? -7 : -14, k = w == CornerGas ? 0 : 2; l.Add(R(w, Close, 0, true, e, e - 7, -12 - k, -30, -99, -40)); l.Add(R(w, Chase, 0, true, e, e - 7, -14 - k, -32, -99, -40)); l.Add(R(w, Hood, 0, true, e, e - 20, -15 - k, -32, -99, -36)); l.Add(R(w, Seat, 0, true, e, e - 8, -15.6 - k, -33, -99, -38)); foreach (var v in new[] { Close, Hood, Seat }) l.Add(R(w, v, 0, false, e, e - 10, -17.4 - k, -26, -99, -36)); }
            foreach (var w in new[] { Full, Cruise, Dirt, DirtLight })
            {
                bool d = w == Dirt || w == DirtLight; double e = w == Cruise ? -22 : w == DirtLight ? -16 : -6.5; double road = w == Cruise ? -34 : -30;
                l.Add(R(w, Close, 0, true, e, e - 6, -99, d ? -99 : road + 2, d ? (w == Dirt ? -24 : -27.9) : -99, -40)); l.Add(R(w, Chase, 0, true, e, e - 7.5, -99, d ? -99 : road, d ? (w == Dirt ? -26 : -28.6) : -99, -42)); l.Add(R(w, Hood, 0, true, e - 2, e - 22, -99, d ? -99 : road, d ? (w == Dirt ? -26 : -30) : -99, -36)); l.Add(R(w, Seat, 0, true, e, e - 11.5, -99, d ? -99 : road - .5, d ? (w == Dirt ? -28 : -31.7) : -99, -33.6));
                foreach (var v in new[] { Close, Hood, Seat }) l.Add(R(w, v, 0, false, e + 1, e - 10, -99, d ? -99 : -26, d ? -18.2 : -99, -36));
                if (!d) { l.Add(R(w, Seat, 1, true, e, e - 6.5, -99, road + 3.5, -99, -28.6)); l.Add(R(w, Seat, 3, true, e, e - 6.4, -99, road + 3.6, -99, -26.6)); l.Add(R(w, Seat, 4, true, e, e - 5.5, -99, road + 4, -99, -24.6)); }
            }
            foreach (var v in new[] { Close, Hood, Seat }) { l.Add(R(Hand, v, 0, true, -20, -26, -12.5, -32, -99, -40)); l.Add(R(Hand, v, 0, false, -20, -26, -15.7, -28, -99, -40)); }
            return l;
        }
        var lever = new Dictionary<string, float> { [Seat] = Sq(-15.7), [Close] = Sq(-28.7), [Hood] = Sq(-29.7) }; var old = new Dictionary<string, float> { [Seat] = Sq(-18.2), [Close] = Sq(-23.7), [Hood] = Sq(-23.7) };
        var pts = Points(Good(), lever); foreach (var p in pts.Where(p => !p.Key)) Console.WriteLine("      not met: " + p.Value); Is(pts.Count > 35 && pts.All(p => p.Key), $"the reckoned table meets all {pts.Count} points");
        var o = Good(); foreach (var r in o) r.now = true; // PC141's rows passed off as the new mix
        var asOld = Good().Where(r => !r.now && r.weight == 0).Select(r => { r.now = true; return r; }).ToList(); var po = Points(asOld, old); foreach (var p in po.Where(p => !p.Key)) Console.WriteLine("      as he heard it: " + p.Value);
        Is(po.Any(p => !p.Key && p.Value.StartsWith("the exhaust")) && po.Any(p => !p.Key && p.Value.Contains("lever")) && po.Any(p => !p.Key && p.Value.StartsWith(DirtLight)) && po.Any(p => !p.Key && p.Value.StartsWith(Cruise)), "PC141's levels do not pass: the exhaust on the hood, the lever, the dirt, the road");
        Is(Points(new List<Row>(), null).All(p => !p.Key), "nothing driven: every point fails and nothing throws"); var few = Good().Where(r => r.what != Dirt).ToList(); Is(Points(few, lever).Count(p => !p.Key) == 5, "without the dirt drive: its own lines fail, no others");
        var brake = Good(); brake[0].brake = 1f; Is(Points(brake, lever).Count(p => !p.Key) == 1, "a corner with the brakes on does not count");

        var v72 = new List<Voice>(); for (int i = 0; i < 60; i++) v72.Add(new Voice { who = "the rest", priority = 128, loud = 1f + i }); for (int i = 0; i < 10; i++) v72.Add(new Voice { who = "own engine", priority = 128, loud = 0.01f }); for (int i = 0; i < 7; i++) v72.Add(new Voice { who = "rivals", priority = 200, loud = 99f }); v72.Add(new Voice { who = "music", priority = 0, loud = 0.0001f });
        var g = GivenUp(v72, 72); Is(g.Count == 6 && g.All(x => x.who == "rivals"), "78 sounds: six rivals' tires fall first, though they are the loudest"); g = GivenUp(v72, 65); Is(g.Count(x => x.who == "own engine") == 6 && !g.Any(x => x.who == "music"), "fewer voices: then quiet engine takes, never the music");
        for (int i = 0; i < v72.Count; i++) if (v72[i].who == "own engine") { var x = v72[i]; x.priority = 16; v72[i] = x; } Is(!GivenUp(v72, 20).Any(x => x.who == "own engine"), "with priority 16 the engine keeps all its takes"); Is(GivenUp(v72, 100).Count == 0, "enough voices: nobody");

        foreach (bool fails in new[] { false, true })
        {
            var log = new List<string>(); Exception told = null; var seen = new List<object>(); var e = Safe(Outer(fails, log), x => told = x); while (e.MoveNext()) seen.Add(e.Current);
            Is(fails ? told is InvalidOperationException && log.Count == 1 && seen.Count == 1 : told == null && log.Count == 3 && seen.Count == 3, fails ? "a part that throws is told and ended, the caller goes on" : "a part that runs through gives every step");
        }
        var t = ForHim(Good(), lever, old, 81, 9); Console.Write(Text(t)); Is(t.Count == 16 && !t.Skip(1).Take(14).Any(r => r[3] == "--"), "the table for him has every number"); Is(ForHim(new List<Row>(), null, null, -1, 0).Skip(1).All(r => r[3] == "--"), "and none it was not given");
        if (a.Length > 0) System.IO.File.WriteAllText(a[0], Html(t, "Test of the table", "reckoned numbers, not measured"));
        Console.WriteLine(Head()); Console.WriteLine(Line(Good()[0])); Is(Csv(Good()).Split('\n').Length == Good().Count + 2, "the csv has a line for each row");
        Console.WriteLine(bad == 0 ? "JUDGE TEST OK" : $"JUDGE TEST FAILED ({bad})"); return bad == 0 ? 0 : 1;
    }
}
