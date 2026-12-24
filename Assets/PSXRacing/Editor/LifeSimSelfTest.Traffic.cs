using System.Collections.Generic;
using System.Linq;
using PSXRacing.City;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// The traffic's lists (2026-12-24, the owner's slide 5: an old body must not come back once its updated model is in). It holds
    /// for a build with and without the pack's kit. When a line is added to TrafficModels.TakenOver these say whether the new car is
    /// ready: it loads, has paints, has a far mesh that stands on the road and ends where the car does.
    /// </summary>
    public static partial class LifeSimSelfTest
    {
        /// <summary>Only the traffic's lists: seconds, no scene build. Writes PSXRacing_selftest_traffic.txt.</summary>
        public static void RunTraffic()
        {
            log = new System.Text.StringBuilder();
            failures = 0;
            Guard(nameof(TestTrafficMix), TestTrafficMix);
            Line(failures == 0 ? "TRAFFIC SELF-TEST OK" : "TRAFFIC SELF-TEST FAILED (" + failures + ")");
            System.IO.File.WriteAllText(
                System.IO.Path.Combine(Application.dataPath, "../PSXRacing_selftest_traffic.txt"), log.ToString());
        }

        static void TestTrafficMix()
        {
            Line("TRAFFIC: old bodies and the models that took their place");
            bool was = TrafficModels.ShowOld;
            TrafficModels.ShowOld = false; TrafficModels.Reset();
            try
            {
                Line("  the pack's kit: " + (TrafficModels.On ? TrafficModels.KitCount + " bodies" : "not in this project"));
                foreach (var p in TrafficModels.Successors)
                {
                    Check(!TrafficModels.Retired(p.Value), p.Key + " gives way to a model that is itself on the road", p.Value);
                    var d = CarModelLibrary.Load(p.Value);
                    Check(d != null && d.key == p.Value, p.Value + " is in the build", d != null ? d.key : "nothing");
                    var l = TrafficModels.Load(p.Key);
                    Check(l != null && l.key == p.Value, "whoever asks for " + p.Key + " gets it", l != null ? l.key : "nothing");
                }
                foreach (var key in TrafficModels.Successors.Values.Distinct())
                {
                    var d = CarModelLibrary.Load(key);
                    if (d == null) continue;
                    var f = d.farMesh;
                    Check(f != null, key + " has a far mesh");
                    if (f == null) continue;
                    int near = d.bodyMesh.triangles.Length / 3 + 4 * (d.wheelMesh.triangles.Length / 3), far = f.triangles.Length / 3;
                    Check(far < 3200 && far * 3 < near + 900, key + ": the far mesh is a third of the near one or less", far + " of " + near);
                    Check(Mathf.Abs(f.bounds.min.y) < 0.02f, key + ": the far mesh's tyres touch the road", f.bounds.min.y.ToString("0.000") + " m");
                    float ends = Mathf.Max(Mathf.Abs(f.bounds.min.z - d.bodyMesh.bounds.min.z), Mathf.Abs(f.bounds.max.z - d.bodyMesh.bounds.max.z),
                                           Mathf.Abs(f.bounds.min.x - d.bodyMesh.bounds.min.x), Mathf.Abs(f.bounds.max.x - d.bodyMesh.bounds.max.x));
                    Check(ends < 0.02f, key + ": near and far end at the same place", (ends * 1000f).ToString("0") + " mm");
                }
                Mix("the city's pool", Enumerable.Range(0, TrafficModels.CityMixLength).Select(TrafficModels.CityKey).ToArray());
                Mix("a race's traffic", Enumerable.Range(0, 25).Select(TrafficModels.RaceKey).ToArray());
                var lots = CityPropKit.ParkedNow;
                Check(!lots.Any(TrafficModels.Retired), "no old body stands in a car park", string.Join(" ", lots.Distinct()));
                Check(lots.Length == 12, "the car parks' list keeps its twelve places (the baked tiles count on them)", lots.Length);
                // six paints before the first comes round again
                var saloon = CarModelLibrary.Load("crown_victoria");
                Check(saloon.SkinCount >= 6, "the full-size sedan has six paints", saloon.SkinCount);
                var got = new HashSet<int>();
                for (int i = 0; i < saloon.SkinCount; i++) got.Add(TrafficModels.NextPaint(saloon));
                Check(got.Count == saloon.SkinCount, "every paint is out before one comes twice", got.Count);
            }
            finally { TrafficModels.ShowOld = was; TrafficModels.Reset(); }
        }

        static void Mix(string what, string[] keys)
        {
            Check(!keys.Any(TrafficModels.Retired), what + ": no old body in it", keys.Length + " places, " + keys.Distinct().Count() + " bodies");
            if (!TrafficModels.On) return;   // (without the pack the list is the owner's and the catalogue's few: the shares below are the pack build's)
            Check(!Enumerable.Range(1, keys.Length - 1).Any(i => keys[i] == keys[i - 1]), what + ": no body follows itself");
            int Share(params string[] of) => keys.Count(k => of.Contains(k));
            int full = Share("crown_victoria", "fullsize_taxi", "fullsize_police", "fullsize_trooper");
            Check(full * 4 <= keys.Length + 3, what + ": the full-size family is a quarter at most", full + " of " + keys.Length);
            foreach (var g in keys.GroupBy(k => k)) if (g.Count() * 7 > keys.Length + 6) Check(false, what + ": " + g.Key + " is too often on the road", g.Count());
        }
    }
}
