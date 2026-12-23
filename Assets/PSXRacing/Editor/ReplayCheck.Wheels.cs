using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using PSXRacing;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE WHEELS OF A WHOLE REPLAY (12-23). Every racer's four wheels and every
    /// traffic car's, traced on each physics step of the live race; then the
    /// replay runs from the grid to its last sample at its own speed and the
    /// drawn angle is laid against the live one on the same step. The two halves
    /// of the owner's complaint of 12-22 are both in it: a wheel that turns at
    /// another speed than its car's, and one that runs backwards at 65 mph.
    /// </summary>
    [DefaultExecutionOrder(5000)]
    public class WheelTrace : MonoBehaviour
    {
        public RaceManager rm; public TrafficSystem traffic;
        public float start;
        readonly List<float> clock = new List<float>();
        readonly List<float[]> deg = new List<float[]>();   // racers x 4, then the traffic; NaN = not there
        readonly List<float[]> mps = new List<float[]>();
        int Cars => rm.allCars.Count;

        public sealed class Tally { public string name; public List<float> off = new List<float>(); public int against, steps; public float fastest, worst, worstAt, worstMps; }
        public readonly List<Tally> Racers = new List<Tally>();
        public readonly Tally Traffic = new Tally { name = "traffic" };
        float[] last; int lastAt = -1;

        void FixedUpdate()
        {
            if (rm == null) return;
            if (!RaceReplay.Playing) { Live(); return; }
            var rp = RaceReplay.Instance;
            int k = At(rp.RecordStartFixedTime + rp.ReplayTime);
            if (k < 0) { last = null; return; }
            var now = Shown();
            for (int i = 0; i < now.Length && i < deg[k].Length; i++)
            {
                if (float.IsNaN(now[i]) || float.IsNaN(deg[k][i])) continue;
                bool racer = i < Cars * 4;
                var t = Traffic;
                if (racer) { while (Racers.Count <= i / 4) Racers.Add(new Tally { name = rm.allCars[Racers.Count] != null ? rm.allCars[Racers.Count].name : "?" }); t = Racers[i / 4]; }
                float v = mps[k][racer ? i / 4 : Cars + i - Cars * 4], off = Mathf.Abs(Mathf.DeltaAngle(deg[k][i], now[i]));
                t.off.Add(off); t.fastest = Mathf.Max(t.fastest, v);
                if (off > t.worst) { t.worst = off; t.worstAt = rp.ReplayTime; t.worstMps = v; }
                if (last == null || lastAt < 0 || k <= lastAt || k - lastAt > 2 || float.IsNaN(last[i]) || float.IsNaN(deg[lastAt][i])) continue;
                float live = Mathf.DeltaAngle(deg[lastAt][i], deg[k][i]), shown = Mathf.DeltaAngle(last[i], now[i]);
                t.steps++;
                if (Mathf.Abs(live) > 8f && Mathf.Abs(live) < 170f && live * shown < 0f && Mathf.Abs(shown) > 4f) t.against++;
            }
            last = now; lastAt = k;
        }

        void Live()
        {
            int nT = traffic != null ? traffic.PoolCount : 0;
            var d = new float[Cars * 4 + nT]; var v = new float[Cars + nT];
            for (int c = 0; c < Cars; c++)
            {
                var car = rm.allCars[c];
                v[c] = car != null ? Mathf.Abs(car.forwardSpeed) : 0f;
                for (int w = 0; w < 4; w++) d[c * 4 + w] = car != null ? car.WheelMeshDeg(w) : float.NaN;
            }
            for (int j = 0; j < nT; j++)
            {
                d[Cars * 4 + j] = traffic.PoolOn(j) ? traffic.PoolSpin(j) : float.NaN;
                v[Cars + j] = traffic.PoolOn(j) ? traffic.PoolCar(j).GetComponent<Rigidbody>().linearVelocity.magnitude : 0f;
            }
            clock.Add(Time.fixedTime); deg.Add(d); mps.Add(v);
        }

        float[] Shown()
        {
            int nT = traffic != null ? traffic.PoolCount : 0;
            var d = new float[Cars * 4 + nT];
            for (int c = 0; c < Cars; c++)
                for (int w = 0; w < 4; w++) { var car = rm.allCars[c]; d[c * 4 + w] = car != null && car.wheelMeshes != null && car.wheelMeshes[w] != null ? RaceReplay.RollOf(car.wheelMeshes[w]) : float.NaN; }
            for (int j = 0; j < nT; j++) d[Cars * 4 + j] = traffic.PoolOn(j) ? traffic.PoolSpin(j) : float.NaN;
            return d;
        }

        int At(float fixedTime)
        {
            int lo = 0, hi = clock.Count - 1;
            if (hi < 0) return -1;
            while (lo < hi) { int m = (lo + hi) / 2; if (clock[m] < fixedTime - Time.fixedDeltaTime * 0.5f) lo = m + 1; else hi = m; }
            return Mathf.Abs(clock[lo] - fixedTime) <= Time.fixedDeltaTime * 0.5f ? lo : -1;
        }

        public void Clear() { Racers.Clear(); Traffic.off.Clear(); Traffic.against = Traffic.steps = 0; Traffic.worst = Traffic.fastest = 0f; last = null; lastAt = -1; }
    }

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
