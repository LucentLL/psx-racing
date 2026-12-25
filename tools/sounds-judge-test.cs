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
            foreach (var w in new[] { CornerGas, CornerLight })
            {
                // (the levels measured on 12-25: PC141 -13.8 from everywhere, PC142 by camera, and what a corner adds since)
                double e = w == CornerGas ? -12 : -20.9, k = w == CornerGas ? 0 : 1;
                foreach (var v in new[] { (Close, -10.8, 2.2, 0.0), (Chase, -12.9, 3.0, -0.6), (Hood, -13.8, 3.0, -2.4), (Seat, -14.5, 3.6, -6.0) })
                {
                    l.Add(R(w, v.Item1, 0, true, e + v.Item4, e - 7, v.Item2 - k + v.Item3, -30, -99, -40)); var o142 = R(w, v.Item1, 0, true, e + v.Item4, e - 7, v.Item2 - k, -30, -99, -40); o142.was142 = true; l.Add(o142);
                    l.Add(R(w, v.Item1, 0, false, e + (v.Item1 == Seat ? -7 : 0), e - 10, -13.8, -28, -99, -34));
                }
            }
            foreach (var w in new[] { Full, Cruise, Dirt, DirtLight })
            {
                bool d = w == Dirt || w == DirtLight; double e = w == Cruise ? -22 : w == DirtLight ? -16 : -6.5; double road = w == Cruise ? -34 : -30;
                l.Add(R(w, Close, 0, true, e, e - 6, -99, d ? -99 : road + 2, d ? (w == Dirt ? -24 : -27.9) : -99, -40)); l.Add(R(w, Chase, 0, true, e, e - 7.5, -99, d ? -99 : road, d ? (w == Dirt ? -26 : -28.6) : -99, -42)); l.Add(R(w, Hood, 0, true, e - 2, e - 22, -99, d ? -99 : road, d ? (w == Dirt ? -26 : -30) : -99, -36)); l.Add(R(w, Seat, 0, true, e, e - 11.5, -99, d ? -99 : road - .5, d ? (w == Dirt ? -28 : -31.7) : -99, -33.6));
                foreach (var v in new[] { Close, Hood, Seat }) l.Add(R(w, v, 0, false, e + 1, e - 10, -99, d ? -99 : -26, d ? -18.2 : -99, -36));
                if (!d) { l.Add(R(w, Seat, 1, true, e, e - 6.5, -99, road + 3.5, -99, -28.6)); l.Add(R(w, Seat, 3, true, e, e - 6.4, -99, road + 3.6, -99, -26.6)); l.Add(R(w, Seat, 4, true, e, e - 5.5, -99, road + 4, -99, -24.6)); }
            }
            foreach (var v in new[] { Close, Hood, Seat }) { l.Add(R(Hand, v, 0, true, -20, -26, -12.5, -32, -99, -40)); l.Add(R(Hand, v, 0, false, -20, -26, -15.7, -28, -99, -40)); var h = R(Hand, v, 0, true, -20, -26, -12.6, -32, -99, -40); h.was142 = true; l.Add(h); }
            return l;
        }
        var lever = new Dictionary<string, float> { [Seat] = Sq(-15.7), [Close] = Sq(-28.7), [Hood] = Sq(-29.7) }; var old = new Dictionary<string, float> { [Seat] = Sq(-18.2), [Close] = Sq(-23.7), [Hood] = Sq(-23.7) };
        var pts = Points(Good(), lever); foreach (var p in pts.Where(p => !p.Key)) Console.WriteLine("      not met: " + p.Value); Is(pts.Count > 35 && pts.All(p => p.Key), $"the reckoned table meets all {pts.Count} points");
        var o = Good(); foreach (var r in o) r.now = true; // PC141's rows passed off as the new mix
        var asOld = Good().Where(r => !r.now && r.weight == 0).Select(r => { r.now = true; return r; }).ToList(); var po = Points(asOld, old); foreach (var p in po.Where(p => !p.Key)) Console.WriteLine("      as he heard it: " + p.Value);
        Is(po.Any(p => !p.Key && p.Value.StartsWith("the exhaust")) && po.Any(p => !p.Key && p.Value.Contains("lever")) && po.Any(p => !p.Key && p.Value.StartsWith(DirtLight)) && po.Any(p => !p.Key && p.Value.StartsWith(Cruise)), "PC141's levels do not pass: the exhaust on the hood, the lever, the dirt, the road");
        // PC142's corners passed off as the new ones; a handbrake that grew with the corners
        var p142 = Good(); p142.RemoveAll(r => r.now && !r.was142 && (r.what == CornerGas || r.what == CornerLight)); foreach (var r in p142.Where(r => r.was142 && r.what != Hand).ToList()) { var n = R(r.what, r.view, 0, true, -12, -18, 0, -30, -99, -40); Array.Copy(r.mean, n.mean, n.mean.Length); p142.Add(n); }
        var f142 = Points(p142, lever).Where(p => !p.Key).Select(p => p.Value).ToList(); foreach (var x in f142) Console.WriteLine("      PC142's corners: " + x); Is(f142.Count(x => x.StartsWith(CornerGas)) == 5 && f142.Any(x => x.Contains("the seat: the screech")) && f142.Count(x => x.StartsWith(CornerLight)) == 3, "PC142's corners do not pass: from every camera, and the seat's distance to the engine");
        var grew = Good(); foreach (var r in grew.Where(r => r.what == Hand && r.now && !r.was142)) r.mean[(int)Part.Screech] *= 1.6f; Is(Points(grew, lever).Count(p => !p.Key) == 3, "a handbrake that grew by 2 dB does not pass");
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
        var t = ForHim(Good(), lever, old, 81, 9); Console.Write(Text(t)); Is(t.Count == 25 && t.All(r => r.Length == 5) && !t.Skip(1).Take(23).Any(r => r[3] == "--" || r[4] == "--"), "the table for him has every number"); Is(ForHim(new List<Row>(), null, null, -1, 0).Skip(1).All(r => r[3] == "--"), "and none it was not given");
        if (a.Length > 0) System.IO.File.WriteAllText(a[0], Html(t, "Test of the table", "reckoned numbers, not measured"));
        Console.WriteLine(Head()); Console.WriteLine(Line(Good()[0])); Is(Csv(Good()).Split('\n').Length == Good().Count + 2, "the csv has a line for each row");
        Console.WriteLine(bad == 0 ? "JUDGE TEST OK" : $"JUDGE TEST FAILED ({bad})"); return bad == 0 ? 0 : 1;
    }
}
