// The game's own SoundTable, Screech and RollAudio rules run outside Unity, for tools/sound-mix-report.mjs (which compiles and runs
// this against the assembly that tools/typecheck.ps1 made). In: one line per frame. Out: the tables, then the tyres' voices per frame.
using System; using System.Globalization; using System.IO; using System.Text;
using PSXRacing;
static class Dump
{
    static float F(string s) => float.Parse(s, CultureInfo.InvariantCulture);
    static void Main(string[] a)
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        var o = new StringBuilder();
        for (int w = 0; w <= 4; w++) for (int p = 0; p < (int)SoundTable.Place.COUNT; p++) for (int s = 0; s < (int)SoundTable.Src.COUNT; s++)
            o.Append($"T {w} {(SoundTable.Place)p} {(SoundTable.Src)s} {SoundTable.Level((SoundTable.Src)s, (SoundTable.Place)p, w):F2} {SoundTable.CutOff((SoundTable.Src)s, (SoundTable.Place)p, w):F0}\n");
        for (int p = 0; p < (int)SoundTable.Place.COUNT; p++) o.Append($"C {(SoundTable.Place)p} {SoundTable.CornerUp((SoundTable.Place)p, 1f, 0f):F2}\n");
        foreach (var l in File.ReadLines(a[1])) if (l.StartsWith("F ")) o.Append($"I {l.Substring(2)} {SoundTable.TakesAre(l.Substring(2), false):F2} {SoundTable.TakesAre(l.Substring(2), true):F2}\n");
        for (int m = 0; m <= 80; m++) o.Append($"R {m} {RollAudio.RoadLevel(m):F2} {RollAudio.DirtLevel(m):F2} {RollAudio.RoadLevel2(m):F2} {RollAudio.DirtLevel2(m):F2} {RollAudio.Fast(m):F3} {WindAudio.LowGain(m):F4} {WindAudio.HighGain(m):F4} {WindAudio.HighPitch(m):F3}\n");
        for (int t = 0; t <= 20; t++) o.Append($"U {t / 20f:F2} {SoundTable.Under(0f, 0f, t / 20f, 0):F2} {SoundTable.Under(0f, 0f, t / 20f, 1):F2}\n");
        for (int w = 0; w <= 4; w++) for (int r = 0; r <= 90; r++) for (int t = 0; t <= 4; t++) o.Append($"D {w} {r * 100} {t / 4f:F2} {RollAudio.Drone(r * 100, t / 4f, w):F2}\n");
        Screech front = default, rear = default; string on = "";
        foreach (var l in File.ReadLines(a[0]))
        {
            var x = l.Split(' ');
            if (x[0] != on) { on = x[0]; front = rear = default; }
            float speed = F(x[1]), turn = F(x[2]);
            var t = new Screech.Tyre[4];
            for (int i = 0; i < 4; i++) { int k = 3 + i * 7; t[i] = new Screech.Tyre { use = F(x[k]), along = F(x[k + 1]), across = F(x[k + 2]), load = F(x[k + 3]), wet = F(x[k + 4]), hard = x[k + 5] == "1", spins = x[k + 6] == "1" }; }
            front.Ease(Screech.Axle(t[0], t[1], speed, turn, Screech.OnsetStreet), 1f / 60f);
            rear.Ease(Screech.Axle(t[2], t[3], speed, turn, Screech.OnsetStreet), 1f / 60f);
            o.Append("S ").Append(on);
            foreach (var s in new[] { front, rear }) o.Append($" {s.scrub:F5} {s.scrubP:F4} {s.slide:F5} {s.slideP:F4} {s.lockUp:F5} {s.lockP:F4} {s.spin:F5} {s.spinP:F4}");
            o.Append('\n');
        }
        File.WriteAllText(a[2], o.ToString());
    }
}
