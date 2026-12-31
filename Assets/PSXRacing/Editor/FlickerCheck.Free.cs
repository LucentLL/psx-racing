using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// PICTURES THAT DO NOT WAIT FOR ONE ANOTHER (round LAMPSTILL-1230). The still check reads each picture back before the next is
    /// begun, so processor and card go in step: an order of drawing that only goes wrong when several pictures are under way would
    /// never show. Here every frame is drawn once and read back whenever the card is done with it (PSX_FLK_FREE seconds in the race,
    /// the running replay and the pause). One line per picture: its light over all, on the lower half, the greatest change of a block
    /// of 40 pixels against the picture before; the two pictures of a jump are kept.
    /// And what one push of the headlight table costs the main thread, by the switches (PSX_FLK_COST=1).
    /// </summary>
    public partial class FlickerCheckRunner
    {
        IEnumerator Free(string part, float secs)
        {
            stage = part + " (free)";
            var csv = new StringBuilder("picture,frame,real,tape,standing,mean,low,block,at,pools,pooldraws,ex,ez,dipbefore,peakbefore\n");
            // (a light that is gone for ONE picture: blocks of the picture before that lie under both its neighbours by over 3 levels; the strongest six
            // are written at the end with both neighbours, whatever the road does meanwhile)
            float[] was2 = null; byte[] picWas2 = null; int noWas = -1; var spikes = new List<(int score, bool dip, int no, byte[] a, byte[] b, byte[] c)>();
            float[] was = null; byte[] picWas = null; int got = 0, asked = 0, jumps = 0, kept = 0; float t0 = Time.realtimeSinceStartup, most = 0f; float lowMin = 999f, lowMax = 0f;
            var draws = typeof(CarLights).GetProperty("PoolDraws", BindingFlags.Static | BindingFlags.Public);
            while (Time.realtimeSinceStartup - t0 < secs)
            {
                bool done = false;
                lateWork = () =>
                {
                    done = true;
                    var cam = Camera.main; if (cam == null) return;
                    EnsureTargets(cam);
                    var request = new RenderPipeline.StandardRequest { destination = rt };
                    if (!RenderPipeline.SupportsRenderRequest(cam, request)) return;
                    RenderPipeline.SubmitRenderRequest(cam, request);
                    int no = asked++, frame = Time.frameCount, pools = CarLights.PoolLamps; float real = Time.unscaledTime; var eye = cam.transform.position; bool stands = PictureClock.Standing;
                    string tape = RaceReplay.Playing && RaceReplay.Instance != null ? RaceReplay.Instance.ReplayTime.ToString("0.000", Inv) : "", drawn = draws != null ? draws.GetValue(null).ToString() : "";
                    AsyncGPUReadback.Request(rt, 0, TextureFormat.RGBA32, r =>
                    {
                        if (r.hasError) { csv.Append(no).Append(",error\n"); return; }
                        var d = r.GetData<byte>().ToArray(); const int B = 40; int bx = W / B, by = H / B;
                        var now = new float[bx * by]; double all = 0, low = 0;
                        for (int j = 0; j < by; j++) for (int i = 0; i < bx; i++)
                        {
                            long s = 0;
                            for (int y = j * B; y < j * B + B; y += 2) { int o = (y * W + i * B) * 4; for (int x = 0; x < B; x += 2, o += 8) s += 299 * d[o] + 587 * d[o + 1] + 114 * d[o + 2]; }
                            float v = s / 1000f / (B * B / 4); now[j * bx + i] = v; all += v; if (j < by / 2) low += v;
                        }
                        float best = 0f; int at = 0;
                        if (was != null) for (int i = 0; i < now.Length; i++) { float c = Mathf.Abs(now[i] - was[i]); if (c > best) { best = c; at = i; } }
                        float lo = (float)(low / (bx * (by / 2))); got++; most = Mathf.Max(most, best); lowMin = Mathf.Min(lowMin, lo); lowMax = Mathf.Max(lowMax, lo);
                        csv.Append(no).Append(',').Append(frame).Append(',').Append(real.ToString("0.0000", Inv)).Append(',').Append(tape).Append(',').Append(stands ? 1 : 0).Append(',').Append((all / now.Length).ToString("0.00", Inv)).Append(',')
                           .Append(lo.ToString("0.00", Inv)).Append(',').Append(best.ToString("0.0", Inv)).Append(',').Append(at % bx).Append(' ').Append(at / bx).Append(',').Append(pools).Append(',').Append(drawn).Append(',').Append(eye.x.ToString("0.0", Inv)).Append(',').Append(eye.z.ToString("0.0", Inv));
                        int dip = 0, peak = 0;
                        if (was2 != null) for (int i = 0; i < now.Length; i++) { if (was[i] < Mathf.Min(was2[i], now[i]) - 3f) dip++; else if (was[i] > Mathf.Max(was2[i], now[i]) + 3f) peak++; }
                        csv.Append(',').Append(dip).Append(',').Append(peak).Append('\n');
                        int score = Mathf.Max(dip, peak);
                        if (score >= 3 && (spikes.Count < 6 || score > spikes[spikes.Count - 1].score))
                        {
                            if (spikes.Count == 6) spikes.RemoveAt(5);
                            spikes.Add((score, dip >= peak, noWas, picWas2, picWas, d)); spikes.Sort((x, y) => y.score.CompareTo(x.score));
                        }
                        was2 = was; picWas2 = picWas; noWas = no;
                        if (best > 12f) { jumps++; if (kept < 8) { kept++; Keep(part + "_free_" + no.ToString("00000") + "_before", picWas); Keep(part + "_free_" + no.ToString("00000") + "_after", d); } }
                        was = now; picWas = d;
                    });
                };
                yield return null;
                while (!done) yield return null;
            }
            AsyncGPUReadback.WaitAllRequests();
            yield return null;
            for (int i = 0; i < spikes.Count; i++) { string n = part + "_once" + i + "_" + (spikes[i].dip ? "dip" : "peak") + spikes[i].score + "_" + spikes[i].no.ToString("00000"); Keep(n + "_a", spikes[i].a); Keep(n + "_b", spikes[i].b); Keep(n + "_c", spikes[i].c); }
            FlickerCheck.Line("ONCE " + part + ": pictures of which blocks are darker or brighter than in both neighbours: " + (spikes.Count == 0 ? "none" : string.Join(", ", spikes.ConvertAll(x => x.no + (x.dip ? " dip " : " peak ") + x.score))));
            try { File.WriteAllText(Path.Combine(OutDir, part + "_free.csv"), csv.ToString()); if (kept == 0) Keep(part + "_free_last", picWas); } catch (System.Exception e) { FlickerCheck.Line("could not write: " + e.Message); }
            FlickerCheck.Line("FREE " + part + ": " + got + " of " + asked + " pictures in " + (Time.realtimeSinceStartup - t0).ToString("0.0", Inv) + " s, none waited for; a block of 40 pixels moved by over 12 levels in " + jumps + ", at most " + most.ToString("0.0", Inv) + "; light of the lower half " + lowMin.ToString("0.0", Inv) + ".." + lowMax.ToString("0.0", Inv));
        }

        void Keep(string name, byte[] px)
        {
            if (px == null) return;
            var t = new Texture2D(W, H, TextureFormat.RGBA32, false); t.LoadRawTextureData(px); t.Apply(false);
            try { File.WriteAllBytes(Path.Combine(OutDir, name + ".jpg"), t.EncodeToJPG(92)); } catch (System.Exception) { }
            Destroy(t);
        }

        /// <summary>PushGlobals on the main thread, 400 times for each setting in turns, the median: PC150's ground, the ground that
        /// follows; and with STEADY MAP the view's push that finds its map as it was (a pause) and the push after the cars have moved,
        /// which leaves the pools to the view's.</summary>
        void Cost()
        {
            const BindingFlags S = BindingFlags.Static | BindingFlags.Public;
            var follow = typeof(CarLights).GetField("PoolFollows", S); var once = typeof(CarLights).GetField("PoolOnce", S); var frame = typeof(CarLights).GetField("poolLampFrame", AnyField);
            if (follow == null) { FlickerCheck.Line("COST: this code has no cure in it"); return; }
            object f0 = follow.GetValue(null), o0 = once?.GetValue(null);
            var view = typeof(CarLights).GetMethod("PushForView", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            System.Action push = CarLights.PushGlobals, look = view != null ? (System.Action)System.Delegate.CreateDelegate(typeof(System.Action), view) : push;
            var t = new[] { new List<double>(), new List<double>(), new List<double>(), new List<double>() }; var w = new System.Diagnostics.Stopwatch();
            for (int k = 0; k < 1600; k++)
            {
                int m = k % 4; if (m >= 2 && once == null) continue;
                follow.SetValue(null, m > 0); once?.SetValue(null, m >= 2);
                if (m >= 2) look();   // (this one may draw)
                if (frame != null) foreach (var l in CarLights.ProbeAll) if (l != null) frame.SetValue(l, -1);
                var now = m == 2 ? look : push; w.Restart(); now(); w.Stop(); t[m].Add(w.Elapsed.TotalMilliseconds * 1000.0);
            }
            follow.SetValue(null, f0); once?.SetValue(null, o0);
            string M(List<double> l) { if (l.Count == 0) return "-"; l.Sort(); return l[l.Count / 2].ToString("0.0", Inv) + " us (10th " + l[l.Count / 10].ToString("0.0", Inv) + ")"; }
            FlickerCheck.Line("COST of one push on the main thread, median of 400, " + CarLights.PoolLamps + " pool lamps: ground held " + M(t[0]) + ", ground follows " + M(t[1]) + ", STEADY MAP: the view's push when nothing has changed " + M(t[2]) + ", the push before it " + M(t[3]));
        }
    }
}
