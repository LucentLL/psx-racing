using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using PSXRacing;

namespace PSXRacing.EditorTools
{
    public partial class ReplayCheckRunner
    {
        /// <summary>The whole replay from the grid, at its own speed, the wheels read on every step.</summary>
        IEnumerator WatchWheels(RaceReplay rp, WheelTrace w)
        {
            rp.Seek(0f, hard: true);
            yield return null; yield return new WaitForFixedUpdate();
            w.Clear();
            float was = rp.ReplayTime, t0 = Time.realtimeSinceStartup;
            while (rp.ReplayTime >= was && rp.ReplayTime < rp.Duration - 0.1f && Time.realtimeSinceStartup - t0 < 600f) { was = rp.ReplayTime; yield return new WaitForFixedUpdate(); }
            ReplayCheck.Check(was > rp.Duration - 0.5f, "the whole replay ran", was.ToString("0.0") + " of " + rp.Duration.ToString("0.0") + " s");
            var all = new List<WheelTrace.Tally>(w.Racers) { w.Traffic };
            foreach (var t in all)
            {
                if (t.off.Count == 0) { ReplayCheck.log.AppendLine("  note wheels, " + t.name + ": nothing seen"); continue; }
                t.off.Sort();
                float p95 = t.off[(int)(0.95f * (t.off.Count - 1))], mid = t.off[t.off.Count / 2];
                ReplayCheck.Check(p95 < 20f && t.against <= t.steps / 200,
                                  "wheels, " + t.name + ": the replay turns them as the race did (up to " + (t.fastest * 2.237f).ToString("0") + " mph)",
                                  "off by " + mid.ToString("0.0") + " deg half of the time, under " + p95.ToString("0.0") + " deg 95 % of it, worst " + t.worst.ToString("0") + " deg at " + t.worstAt.ToString("0.0") + " s, " + (t.worstMps * 2.237f).ToString("0") + " mph; " +
                                  t.against + " of " + t.steps + " steps against the way");
            }
        }
    }
}
