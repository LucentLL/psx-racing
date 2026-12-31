using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE CAMCORDER'S LIGHT METER, both ways over the same stretch of tape (round LAMPSTILL-1230; PSX_FLK_METER = seconds of tape a
    /// pass, from tape second PSX_FLK_METERAT). Four passes: as it was, steady, steady, as it was. For every picture the eye's own pixel
    /// is read (adapted light, this picture's light) and the exposure worked out from it as the shader does, beside the light of the
    /// finished picture. TREMBLE = how far a picture's exposure lies off the middle of its two neighbours: the car's drive and the
    /// camera's pan change it slowly and fall out, what jumps to and fro from one picture to the next stays.
    /// </summary>
    public partial class FlickerCheckRunner
    {
        IEnumerator Meter(RaceReplay rp, float secs, float from)
        {
            stage = "the camcorder's meter";
            var csv = new StringBuilder("pass,steady,tape,static,adapted,now,exposure,mean\n");
            bool was = CamcorderPass.SteadyMeter; float cap = Camcorder.GainCap; int pass = 0;
            var all = new[] { new List<float>(), new List<float>() }; var light = new[] { new List<float>(), new List<float>() }; var exp = new[] { new List<float>(), new List<float>() }; var formats = new HashSet<string>();
            foreach (int arm in new[] { 0, 1, 1, 0 })
            {
                CamcorderPass.SteadyMeter = arm == 1;
                rp.ToolPause(false); rp.Seek(from, hard: true); yield return null; yield return null;
                var tape = new List<float>(); var still = new List<bool>(); var eyes = new List<Vector2>(); var means = new List<float>(); bool shot = false; float t0 = Time.realtimeSinceStartup;
                while (rp.ReplayTime < from + secs && rp.ReplayTime > from - 1f && Time.realtimeSinceStartup - t0 < secs * 2f + 10f)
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
                        var eye = CamcorderPass.EyeForTools; if (eye == null) return;
                        int k = tape.Count; tape.Add(rp.ReplayTime); still.Add(Camcorder.Static > 0f); eyes.Add(Vector2.zero); means.Add(-1f);
                        bool half = eye.graphicsFormat == GraphicsFormat.R16G16B16A16_SFloat; formats.Add((arm == 1 ? "steady " : "as it was ") + eye.graphicsFormat);
                        bool keep = !shot && rp.ReplayTime > from + secs * 0.6f; if (keep) shot = true; string name = "meter_pass" + pass + (arm == 1 ? "_steady" : "_was");
                        AsyncGPUReadback.Request(eye, 0, r =>
                        {
                            if (r.hasError) return;
                            if (half) { var h = r.GetData<ushort>(); eyes[k] = new Vector2(Mathf.HalfToFloat(h[0]), Mathf.HalfToFloat(h[1])); }
                            else { var b = r.GetData<byte>(); eyes[k] = new Vector2(b[0] / 255f, b[1] / 255f); }
                        });
                        AsyncGPUReadback.Request(rt, 0, TextureFormat.RGBA32, r =>
                        {
                            if (r.hasError) return;
                            var d = r.GetData<byte>(); long s = 0; int n = 0;
                            for (int i = 0; i + 2 < d.Length; i += 4 * 7) { s += 299 * d[i] + 587 * d[i + 1] + 114 * d[i + 2]; n++; }
                            means[k] = s / 1000f / n;
                            if (keep) Keep(name, d.ToArray());
                        });
                    };
                    yield return null;
                    while (!done) yield return null;
                }
                AsyncGPUReadback.WaitAllRequests(); yield return null;
                var e = new float[tape.Count];
                for (int i = 0; i < e.Length; i++)
                {
                    float a = Mathf.Max(eyes[i].x * eyes[i].x, 0.002f), n = Mathf.Max(eyes[i].y * eyes[i].y, 0.002f);
                    e[i] = Mathf.Clamp(Mathf.Pow(n / a, 0.65f), 0.45f, 2.3f) * Mathf.Clamp(Mathf.Pow(0.17f / a, 0.42f), 1f, Mathf.Max(1f, cap));
                    csv.Append(pass).Append(',').Append(arm).Append(',').Append(tape[i].ToString("0.000", Inv)).Append(',').Append(still[i] ? 1 : 0).Append(',').Append((eyes[i].x * eyes[i].x).ToString("0.00000", Inv)).Append(',')
                       .Append((eyes[i].y * eyes[i].y).ToString("0.00000", Inv)).Append(',').Append(e[i].ToString("0.0000", Inv)).Append(',').Append(means[i].ToString("0.000", Inv)).Append('\n');
                    if (tape[i] < from + 1f || still[i]) continue;   // (the eye opens after a cut)
                    exp[arm].Add(e[i]);
                    if (i < 1 || i + 1 >= e.Length || still[i - 1]) continue;
                    // (the last picture's neighbour behind it is not worked out yet: one picture late)
                    if (i >= 2 && tape[i - 2] >= from + 1f && !still[i - 2])
                    {
                        all[arm].Add(Mathf.Abs(e[i - 1] - 0.5f * (e[i - 2] + e[i])) / e[i - 1] * 100f);
                        if (means[i] > 0f && means[i - 1] > 0f && means[i - 2] > 0f) light[arm].Add(Mathf.Abs(means[i - 1] - 0.5f * (means[i - 2] + means[i])) / means[i - 1] * 100f);
                    }
                }
                FlickerCheck.Line("METER pass " + pass + (arm == 1 ? " steady" : " as it was") + ": " + tape.Count + " pictures, tape " + (tape.Count > 0 ? tape[0].ToString("0.00", Inv) + " to " + tape[tape.Count - 1].ToString("0.00", Inv) : "-") + " s");
                pass++;
            }
            CamcorderPass.SteadyMeter = was;
            string M(List<float> l) { if (l.Count == 0) return "-"; l.Sort(); return "median " + l[l.Count / 2].ToString("0.00", Inv) + " %, 95 of 100 under " + l[l.Count * 95 / 100].ToString("0.00", Inv) + " %, most " + l[l.Count - 1].ToString("0.00", Inv) + " % (" + l.Count + ")"; }
            float A(List<float> l) { float s = 0f; foreach (var x in l) s += x; return l.Count > 0 ? s / l.Count : 0f; }
            FlickerCheck.Line("METER formats: " + string.Join("; ", formats) + "; gain cap " + cap.ToString("0.0", Inv) + "; the default of this build: " + (was ? "steady" : "as it was"));
            FlickerCheck.Line("METER exposure on average: as it was " + A(exp[0]).ToString("0.000", Inv) + ", steady " + A(exp[1]).ToString("0.000", Inv));
            for (int a = 0; a < 2; a++) FlickerCheck.Line("METER TREMBLE " + (a == 1 ? "steady   " : "as it was") + ": the exposure " + M(all[a]) + "; the finished picture " + M(light[a]));
            try { File.WriteAllText(Path.Combine(OutDir, "meter.csv"), csv.ToString()); } catch (System.Exception x) { FlickerCheck.Line("could not write: " + x.Message); }
        }
    }
}
