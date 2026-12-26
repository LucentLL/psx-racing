using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    public static partial class CityMeshes
    {
        /// <summary>No road's own lines between a signal's crosswalks (CitySignals.BareBox.cs). "0": as PC143.</summary>
        public static readonly bool SignalBareOn = System.Environment.GetEnvironmentVariable("PSX_CITY_SIGNALBARE") != "0";
        public static int SbPatches; public static float SbMetres;
        /// <summary>A surveyed junction inside a signal: what its through and carried lines have between the crosswalks is not painted; crosswalk bars, arrows and stop lines are strips of the same list (their half width is over 0.2 m) and stay (the lines are cut where the crosswalk's far edge lies).</summary>
        static void SbBare(CityMap map, Trims trims, JunctionSurfaces.Built js, Vector3 origin)
        {
            if (!SignalBareOn) return; var L = CitySignals.BoxAt(map, trims, js.ownerNode); if (L == null) return; var o = new Vector2(origin.x, origin.z); float off = 0f;
            foreach (var st in throughStrips)
            {
                if ((st.armA < 0 && st.armB < 0) || st.half > 0.2f) continue; bool hit = false; int m = Mathf.Min(st.c.Count - 1, st.paint.Count);
                for (int q = 0; q < m && !hit; q++) if (st.paint[q]) hit = CitySignals.InBox(L, st.c[q] + o) || CitySignals.InBox(L, st.c[q + 1] + o) || CitySignals.InBox(L, 0.5f * (st.c[q] + st.c[q + 1]) + o); if (!hit) continue;
                var c = new List<Vector2>(); var n = new List<Vector2>(); var v = new List<float>(); var p = new List<bool>();
                for (int q = 0; q < m; q++)
                {
                    float len = (st.c[q + 1] - st.c[q]).magnitude; int k = st.paint[q] ? Mathf.Max(1, Mathf.CeilToInt(len / 0.4f)) : 1;
                    for (int i = 0; i < k; i++)
                    {
                        float f = (float)i / k; c.Add(Vector2.Lerp(st.c[q], st.c[q + 1], f)); n.Add(Vector2.Lerp(st.n[q], st.n[q + 1], f).normalized * Mathf.Lerp(st.n[q].magnitude, st.n[q + 1].magnitude, f)); v.Add(Mathf.Lerp(st.v[q], st.v[q + 1], f));
                        bool on = st.paint[q]; if (on && CitySignals.InBox(L, Vector2.Lerp(st.c[q], st.c[q + 1], (i + 0.5f) / k) + o)) { on = false; off += len / k; } p.Add(on);
                    }
                }
                c.Add(st.c[m]); n.Add(st.n[m]); v.Add(st.v[m]);
                for (int i = 0; i < p.Count;) { if (!p[i]) { i++; continue; } int j = i; float run = 0f; while (j < p.Count && p[j]) { run += (c[j + 1] - c[j]).magnitude; j++; } if (run < 0.8f && i > 0) for (int q = i; q < j; q++) p[q] = false; i = j; }   // (no crumb of a dash beside the crosswalk)
                st.c.Clear(); st.c.AddRange(c); st.n.Clear(); st.n.AddRange(n); st.v.Clear(); st.v.AddRange(v); st.paint.Clear(); st.paint.AddRange(p); SpThinStrip(st);
            }
            if (off > 0f) { SbPatches++; SbMetres += off; }
        }
    }
}
