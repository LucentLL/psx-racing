using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace PSXRacing
{
    /// <summary>
    /// THE SOUND CHECK'S ARITHMETIC (Dev/SoundsRun.cs drives, this judges): loudness, the owner's points, the short table for him,
    /// and who loses his voice when more sounds ask than there are voices. Nothing of Unity in here, so tools/sounds-judge-test.cs
    /// can try all of it without Unity.
    /// </summary>
    public static class SoundsJudge
    {
        public enum Part { Engine, Exhaust, Intake, Turbo, Screech, Road, Ground, Drone, Wind, Rest, COUNT }
        public const string Close = "Close", Chase = "Chase", Hood = "Hood", Seat = "Cockpit";
        public const string Full = "full gas 110", Cruise = "cruise 97", CornerGas = "corner on the gas", CornerLight = "corner, light gas", Hand = "handbrake 70", Dirt = "dirt, full gas 72", DirtLight = "dirt, light gas 72";
        /// <summary>Unity's real voices (ProjectSettings/AudioManager.asset).</summary>
        public const int Voices = 72;

        /// <summary>One line of the table: a drive heard from one camera.</summary>
        public sealed class Row
        {
            public string what, view; public int weight; public bool now = true, was142; public float kmh, rpm, use, slide, brake, says;
            public readonly float[] mean = new float[(int)Part.COUNT], most = new float[(int)Part.COUNT];
            public float P(Part p) => mean[(int)p];
            public float Motor => P(Part.Engine) + P(Part.Exhaust);
            public float Outside => P(Part.Exhaust) + P(Part.Road) + P(Part.Ground) + P(Part.Wind) + P(Part.Turbo) + P(Part.Drone);
            public float All { get { float a = 0f; foreach (var m in mean) a += m; return a; } }
            public float Under => Lufs(Motor) - Lufs(P(Part.Road) + P(Part.Ground));
            public float Screech => Lufs(P(Part.Screech)) - Lufs(Motor);
        }
        public struct Voice { public string who, name; public int priority; public float loud; }

        // ---- loudness -------------------------------------------------------------------------------------------
        public static float Lufs(float p) => p <= 1e-9f ? -90f : (float)(-0.691 + 10 * Math.Log10(p));

        /// <summary>A low pass in steps of 12 %: 0 = 200 Hz; none = 99.</summary>
        public static int CutOf(float hz) => hz >= 18000f ? 99 : (int)Math.Round(Math.Log(Math.Max(200f, hz) / 200.0, 1.12));

        /// <summary>Mean square of samples through BS.1770's two filters, its channels summed; "cut" = behind a low pass first. Changes x.</summary>
        public static float Power(float[] x, int ch, double fs, int cut)
        {
            int n = x.Length / Math.Max(1, ch); if (n == 0) return 0f; double sum = 0;
            double K = Math.Tan(Math.PI * 1681.974450955533 / fs), Vh = Math.Pow(10, 3.999843853973347 / 20), Vb = Math.Pow(Vh, 0.4996667741545416), Q = 0.7071752369554196, a0 = 1 + K / Q + K * K;
            double b0 = (Vh + Vb * K / Q + K * K) / a0, b1 = 2 * (K * K - Vh) / a0, b2 = (Vh - Vb * K / Q + K * K) / a0, a1 = 2 * (K * K - 1) / a0, a2 = (1 - K / Q + K * K) / a0;
            double k2 = Math.Tan(Math.PI * 38.13547087602444 / fs), q2 = 0.5003270373238773, d0 = 1 + k2 / q2 + k2 * k2, c1 = 2 * (k2 * k2 - 1) / d0, c2 = (1 - k2 / q2 + k2 * k2) / d0;
            double w = Math.Min(3.0, 2 * Math.PI * 200 * Math.Pow(1.12, cut) / fs), al = Math.Sin(w) / 1.6, cw = Math.Cos(w), g0 = 1 + al, g = (1 - cw) / 2 / g0, h1 = -2 * cw / g0, h2 = (1 - al) / g0;
            for (int o = 0; o < ch; o++)
            {
                double l1 = 0, l2 = 0, m1 = 0, m2 = 0, x1 = 0, x2 = 0, y1 = 0, y2 = 0, z1 = 0, z2 = 0;
                for (int i = 0; i < n; i++)
                {
                    double v = x[i * ch + o];
                    if (cut < 99) { double u = g * (v + 2 * l1 + l2) - h1 * m1 - h2 * m2; l2 = l1; l1 = v; m2 = m1; m1 = u; v = u; }
                    double y = b0 * v + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2, z = y - 2 * y1 + y2 - c1 * z1 - c2 * z2;
                    x2 = x1; x1 = v; y2 = y1; y1 = y; z2 = z1; z1 = z; sum += z * z;
                }
            }
            return (float)(sum / n);
        }

        // ---- the table and the points --------------------------------------------------------------------------------
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        public static string N(float p) { float l = Lufs(p); return l < -60f ? "    - " : l.ToString("0.0", Inv).PadLeft(6); }
        static string D(float db) => (db < 0f ? "" : "+") + db.ToString("0.0", Inv);
        public static string Head() { var b = new StringBuilder("LUFS, reckoned".PadRight(53)); for (int i = 0; i < (int)Part.COUNT; i++) b.Append(((Part)i).ToString().PadLeft(7)); return b.ToString(); }
        public static string Line(Row r)
        {
            var b = new StringBuilder(string.Format(Inv, "{0,-19} {1,-8}{2,-6}{3,-4}{4,4:0} km/h {5,5:0}", r.what, r.view, r.weight > 0 ? "gut " + r.weight : "stock", r.was142 ? "142" : r.now ? "new" : "OLD", r.kmh, r.rpm));
            for (int i = 0; i < r.mean.Length; i++) b.Append(' ').Append(N(r.mean[i]));
            return b.Append(string.Format(Inv, " | engine+exhaust {0} all {1} | road under it {2,5:0.0} dB | screech at most {3}, tire use {4:0.00}", N(r.Motor), N(r.All), r.Under, N(r.most[(int)Part.Screech]), r.use)).ToString();
        }
        public static string Csv(List<Row> rows)
        {
            var b = new StringBuilder("what,camera,weight,mix,kmh,rpm"); for (int i = 0; i < (int)Part.COUNT; i++) b.Append(',').Append((Part)i); b.Append(",engine+exhaust,all,screech at most,the rule's engine\n");
            foreach (var r in rows) { b.Append(string.Format(Inv, "{0},{1},{2},{3},{4:0},{5:0}", r.what.Replace(",", ""), r.view, r.weight, r.was142 ? "pc142" : r.now ? "new" : "old", r.kmh, r.rpm)); foreach (var m in r.mean) b.Append(string.Format(Inv, ",{0:0.0}", Lufs(m))); b.Append(string.Format(Inv, ",{0:0.0},{1:0.0},{2:0.0},{3:0.0}\n", Lufs(r.Motor), Lufs(r.All), Lufs(r.most[(int)Part.Screech]), r.says)); }
            return b.ToString();
        }
        public static Row At(List<Row> rows, string what, string view, int weight = 0, bool now = true, bool was142 = false) => rows.Find(r => r.what == what && r.view == view && r.weight == weight && r.now == now && r.was142 == was142);
        /// <summary>How much louder the tires are than another mix's in the same drive, dB (null = one of them was not driven).</summary>
        public static float? Up(List<Row> rows, string what, string view, bool from142, bool to142 = false) { var a = from142 ? At(rows, what, view, 0, true, true) : At(rows, what, view, 0, false); var b = At(rows, what, view, 0, true, to142); return a == null || b == null ? (float?)null : Lufs(b.P(Part.Screech)) - Lufs(a.P(Part.Screech)); }

        /// <summary>What the owner asked for on 12-25, each with its number. A line that was not driven is a failure, not an exception.</summary>
        public static List<KeyValuePair<bool, string>> Points(List<Row> rows, IDictionary<string, float> lever)
        {
            var l = new List<KeyValuePair<bool, string>>();
            void Add(bool ok, string s) => l.Add(new KeyValuePair<bool, string>(ok, s));
            Row G(string what, string view, int weight = 0, bool now = true) { var r = At(rows, what, view, weight, now); if (r == null) Add(false, $"not driven: {what}, {view}, stage {weight}, {(now ? "new" : "old")}"); return r; }
            foreach (var w in new[] { CornerGas, CornerLight })
            {
                Row o = G(w, Close, 0, false);
                foreach (var v in new[] { Close, Hood, Seat }) { var r = G(w, v); if (r == null) continue; Add(r.brake <= 0f && r.use > 0.9f, $"{w}, {v}: the car was at its limit without braking (tire use {r.use.ToString("0.00", Inv)}, brake {r.brake.ToString("0.0", Inv)})"); Add(r.Screech >= -12f, $"{w}, {v}: the screech is {D(r.Screech)} dB against engine and exhaust (-12 or more)"); }
                var c = At(rows, w, Close); if (o != null && c != null) Add(Lufs(c.P(Part.Screech)) - Lufs(o.P(Part.Screech)) >= 2f, $"{w}, close: the screech is {D(Lufs(c.P(Part.Screech)) - Lufs(o.P(Part.Screech)))} dB against PC141 (2 or more)");
            }
            // (the coordinator, 12-25 05:31: clearly louder than PC141 from everywhere, the handbrake where it was)
            foreach (var v in new[] { Close, Chase, Hood, Seat })
            {
                float least = v == Close ? 4f : 2.5f; var g = Up(rows, CornerGas, v, false); Add(g >= least, $"{CornerGas}, {v}: the screech is {(g.HasValue ? D(g.Value) : "--")} dB against PC141 ({least.ToString("0.0", Inv)} or more)");
                var k = Up(rows, CornerLight, v, false); Add(k >= 0f, $"{CornerLight}, {v}: the screech is {(k.HasValue ? D(k.Value) : "--")} dB against PC141 (not quieter)");
            }
            { var n = At(rows, CornerGas, Seat); var o = At(rows, CornerGas, Seat, 0, false); if (n == null || o == null) Add(false, "not driven: the seat's corner"); else Add(n.Screech >= o.Screech, $"{CornerGas}, the seat: the screech is {D(n.Screech)} dB against engine and exhaust (PC141 {D(o.Screech)}, not below it)"); }
            foreach (var v in new[] { Close, Hood, Seat }) { var h = Up(rows, Hand, v, true); Add(h.HasValue && Math.Abs(h.Value) <= 0.7f, $"{Hand}, {v}: the screech is {(h.HasValue ? D(h.Value) : "--")} dB against PC142 (no more than 0.7 either way)"); }
            foreach (var w in new[] { Full, Cruise, Dirt, DirtLight }) foreach (var v in new[] { Close, Chase, Hood, Seat }) { var r = G(w, v); if (r != null) Add(r.Under >= 8f, $"{w}, {v}: road and dirt are {r.Under.ToString("0.0", Inv)} dB under engine and exhaust (8 or more)"); }
            { var a = G(Full, Close); var d = G(Dirt, Close); if (a != null && d != null) Add(a.P(Part.Road) > 1e-6f && d.P(Part.Ground) > 1e-6f, "and both are there at all"); }
            { var c = G(Full, Close); var h = G(Full, Hood); if (c != null && h != null) { float e = Lufs(c.P(Part.Exhaust)) - Lufs(h.P(Part.Exhaust)), a = Lufs(c.All) - Lufs(h.All); Add(e >= 8f, $"the exhaust is {e.ToString("0.0", Inv)} dB lower on the hood than close behind (8 or more)"); Add(a >= 0f, $"and all together {a.ToString("0.0", Inv)} dB lower there"); } }
            if (lever == null || !lever.ContainsKey(Seat) || !lever.ContainsKey(Close) || !lever.ContainsKey(Hood)) Add(false, "the lever was not measured");
            else foreach (var v in new[] { Close, Hood }) Add(Lufs(lever[Seat]) - Lufs(lever[v]) >= 8f, $"the hand brake's lever is {(Lufs(lever[Seat]) - Lufs(lever[v])).ToString("0.0", Inv)} dB louder in the seat than in the camera {v} (8 or more)");
            { var r = G(Hand, Close); if (r != null) Add(Lufs(r.most[(int)Part.Screech]) > -24f, $"its locked wheels are heard: {N(r.most[(int)Part.Screech]).Trim()} at most"); }
            foreach (var w in new[] { Full, Cruise })
            {
                var s = G(w, Seat); float last = 0f;
                foreach (int g in new[] { 1, 3, 4 }) { var r = G(w, Seat, g); if (r == null || s == null) continue; float o = Lufs(r.Outside) - Lufs(s.Outside), a = Lufs(r.All) - Lufs(s.All); Add(o >= 3f && o >= last - 0.3f && a < 4f, $"{w}, the seat, weight stage {g}: what comes from outside {D(o)} dB (3 or more, no less than the stage before), all together {D(a)} dB (under 4)"); last = o; }
            }
            return l;
        }

        /// <summary>Who has no voice: by priority (0 first), then by loudness, the first <paramref name="real"/> keep theirs.</summary>
        public static List<Voice> GivenUp(List<Voice> all, int real)
        {
            var s = new List<Voice>(all); s.Sort((a, b) => a.priority != b.priority ? a.priority.CompareTo(b.priority) : b.loud.CompareTo(a.loud));
            return s.Count <= real ? new List<Voice>() : s.GetRange(real, s.Count - real);
        }

        // ---- for the owner ------------------------------------------------------------------------------------------
        /// <summary>The short table, one row a remark of his: what, PC141, PC142 (-- where it was not measured).</summary>
        public static List<string[]> ForHim(List<Row> rows, IDictionary<string, float> lever, IDictionary<string, float> leverOld, int voices, int lost)
        {
            var t = new List<string[]> { new[] { "What you said", "What is measured", "PC141", "PC142", "New" } };
            string Q(Func<Row, float> f, string what, string view, bool now, int weight = 0, bool was142 = false) { var r = At(rows, what, view, weight, now, was142); return r == null ? "--" : D(f(r)) + " dB"; }
            string L(IDictionary<string, float> d, string v) => d == null || !d.ContainsKey(v) || !d.ContainsKey(Seat) ? "--" : D(Lufs(d[Seat]) - Lufs(d[v])) + " dB";
            string Ex(bool now) { var c = At(rows, Full, Close, 0, now); var h = At(rows, Full, Hood, 0, now); return c == null || h == null ? "--" : D(Lufs(h.P(Part.Exhaust)) - Lufs(c.P(Part.Exhaust))) + " dB"; }
            string S(string what, string view, bool was) { var d = Up(rows, what, view, false, was); return d.HasValue ? D(d.Value) + " dB" : "--"; }
            foreach (var w in new[] { (CornerGas, "Tire screech, without braking", "hard corner on the gas"), (CornerLight, "Tire screech, without braking", "hard corner, light gas"), (Hand, "Tire screech, handbrake", "handbrake turn at 45 mph") })
                foreach (var v in new[] { Close, Hood, Seat }) t.Add(new[] { w.Item2, w.Item3 + ", " + Say(v) + ": how much louder the tires are than in PC141", "0 dB", S(w.Item1, v, true), S(w.Item1, v, false) });
            foreach (var v in new[] { Close, Hood, Seat }) t.Add(new[] { "Tire screech, without braking", "hard corner on the gas, " + Say(v) + ": screech against engine and exhaust", Q(r => r.Screech, CornerGas, v, false), Q(r => r.Screech, CornerGas, v, true, 0, true), Q(r => r.Screech, CornerGas, v, true) });
            foreach (var v in new[] { Close, Hood, Seat }) t.Add(new[] { "Road noise drowns the engine", "steady 60 mph, " + Say(v) + ": road against engine and exhaust", Q(r => -r.Under, Cruise, v, false), Q(r => -r.Under, Cruise, v, true) });
            foreach (var v in new[] { Close, Hood, Seat }) t.Add(new[] { "Off-road noise drowns the engine", "dirt, light gas, " + Say(v) + ": ground against engine and exhaust", Q(r => -r.Under, DirtLight, v, false), Q(r => -r.Under, DirtLight, v, true) });
            t.Add(new[] { "Exhaust louder on the hood", "full gas: exhaust on the hood against close chase", Ex(false), Ex(true) });
            t.Add(new[] { "Hand brake louder in the cockpit", "the lever: cockpit against close chase", L(leverOld, Close), L(lever, Close) });
            foreach (int g in new[] { 1, 3, 4 }) { var s = At(rows, Cruise, Seat); var r = At(rows, Cruise, Seat, g); t.Add(new[] { "Gutted interior", "steady 60 mph, cockpit, weight stage " + g + ": outside noise against a stock interior", "no change", r == null || s == null ? "--" : D(Lufs(r.Outside) - Lufs(s.Outside)) + " dB" }); }
            t.Add(new[] { "All sounds at once", "seven rivals, traffic, rain: sounds that ask for a voice (72 there are), of them without one", "--", voices < 0 ? "--" : voices + ", " + lost + " without" });
            for (int i = 0; i < t.Count; i++) if (t[i].Length == 4) t[i] = new[] { t[i][0], t[i][1], t[i][2], t[i][3], t[i][3] };   // (nothing changed there since PC142: one number, in both)
            return t;
        }
        static string Say(string v) => v == Seat ? "cockpit" : v == Close ? "close chase" : v == Hood ? "hood" : v;
        public static string Html(List<string[]> t, string head, string foot)
        {
            string E(string s) => s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
            var b = new StringBuilder("<!DOCTYPE html><html lang=\"en\"><head><meta charset=\"utf-8\"><title>" + E(head) + "</title><style>body{font:16px/1.45 'Segoe UI',Arial,sans-serif;max-width:1000px;margin:32px auto;padding:0 16px;color:#1b1b1b;background:#fff}table{border-collapse:collapse;width:100%}td,th{border-bottom:1px solid #ccc;padding:7px 10px;text-align:left;vertical-align:top}td:nth-child(n+3),th:nth-child(n+3){text-align:right;white-space:nowrap}</style></head><body><h1>" + E(head) + "</h1><table>");
            for (int i = 0; i < t.Count; i++) { b.Append("<tr>"); foreach (var c in t[i]) b.Append(i == 0 ? "<th>" : "<td>").Append(E(c)).Append(i == 0 ? "</th>" : "</td>"); b.Append("</tr>"); }
            return b.Append("</table><p>" + E(foot) + "</p></body></html>").ToString();
        }
        public static string Text(List<string[]> t) { var b = new StringBuilder(); foreach (var r in t) b.Append(r[0].PadRight(34)).Append(r[1].PadRight(92)).Append(r[2].PadLeft(10)).Append(r[3].PadLeft(16)).Append(r[4].PadLeft(16)).Append('\n'); return b.ToString(); }

        // ---- a run that goes on --------------------------------------------------------------------------------------
        /// <summary>A coroutine whose exceptions are told instead of ending everything: the parts inside it run in here, the rest of the
        /// run goes on after it.</summary>
        public static IEnumerator Safe(IEnumerator e, Action<Exception> broke)
        {
            var at = new Stack<IEnumerator>(); at.Push(e);
            while (at.Count > 0)
            {
                object o;
                try { if (!at.Peek().MoveNext()) { at.Pop(); continue; } o = at.Peek().Current; }
                catch (Exception x) { broke(x); yield break; }
                if (o is IEnumerator inner) at.Push(inner); else yield return o;
            }
        }
    }
}
