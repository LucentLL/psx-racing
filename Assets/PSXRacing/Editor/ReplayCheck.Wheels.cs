using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using PSXRacing;

namespace PSXRacing.EditorTools
{
    public partial class ReplayCheckRunner
    {
        static string Lens(Camera cam, CarController car, out float away, out float dot)
        {
            away = 0f; dot = -1f;
            if (cam == null || car == null) return "no camera or car";
            Vector3 to = car.transform.position + Vector3.up * 0.7f - cam.transform.position;
            away = to.magnitude; dot = Vector3.Dot(cam.transform.forward, to.normalized);
            return away.ToString("0") + " m from the car, pointed at it " + dot.ToString("0.00");
        }

        /// <summary>PSX_REPLAY_SNAP = a folder: what the camera shows, as the player gets it.</summary>
        static void Shot(Camera cam, string name)
        {
            string dir = System.Environment.GetEnvironmentVariable("PSX_REPLAY_SNAP");
            if (cam == null || string.IsNullOrEmpty(dir)) return;
            System.IO.Directory.CreateDirectory(dir);
            var tex = CarDotsShots.Render(cam, Object.FindFirstObjectByType<PSXCameraOutput>(), true);
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, name + ".png"), tex.EncodeToPNG());
            Object.Destroy(tex);
        }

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
                if (t.off.Count == 0) { ReplayCheck.Note("wheels, " + t.name + ": nothing seen"); continue; }
                t.off.Sort();
                float p95 = t.off[(int)(0.95f * (t.off.Count - 1))], mid = t.off[t.off.Count / 2];
                ReplayCheck.Check(p95 < 20f && t.against <= t.steps / 200,
                                  "wheels, " + t.name + ": the replay turns them as the race did (up to " + (t.fastest * 2.237f).ToString("0") + " mph)",
                                  "off by " + mid.ToString("0.0") + " deg half of the time, under " + p95.ToString("0.0") + " deg 95 % of it, worst " + t.worst.ToString("0") + " deg at " + t.worstAt.ToString("0.0") + " s, " + (t.worstMps * 2.237f).ToString("0") + " mph; " +
                                  t.against + " of " + t.steps + " steps against the way; above " + (WheelTrace.QuickMps * 2.237f).ToString("0") + " mph " + t.quickAgainst + " of " + t.quick);
            }
        }
    }
}
