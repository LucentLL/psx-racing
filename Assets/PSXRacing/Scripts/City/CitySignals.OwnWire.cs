using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    public static partial class CitySignals
    {
        /// <summary>
        /// (MEDIANS-1225) NO APPROACH WITHOUT ITS LIGHT. With the poles off the asphalt in front of the medians (CityMeshes.PoleFoot.cs) a few approaches had no foot left
        /// where a pole used to stand between the halves. The last resort is what real junctions do there: a span wire of the approach's own, from the nearest clear
        /// corner on its right across the lanes to the nearest on its left (or to a pole the junction already has), 40 ft or more past the stop line and in the driver's view.
        /// Only with the foot rule on (PSX_CITY_POLEFOOT=1).
        /// </summary>
        static void OwnWire(Junction j, int i, SignalTile st)
        {
            var a = j.approaches[i]; var A = new List<Vector2>(); var B = new List<Vector2>(); OwnFeet(j, a, 1, A); OwnFeet(j, a, -1, B); float mid = (a.inL + a.inR) * 0.5f;
            foreach (var p in jPoles) { float al = AlongOf(a, p); if (al < 4f || al > ViewFarM + 10f) continue; if (Vector2.Dot(p - a.at, a.Right) > mid) A.Add(p); else B.Add(p); }
            float best = 70f; Vector2 fa = default, fb = default; var hangs = new List<(Vector2 p, float t, int app)>();
            foreach (var p in A) foreach (var q in B) { float span = Vector2.Distance(p, q); if (span < 10f || span >= best || WireHangs(a, p, q, null, i, true) == 0) continue; best = span; fa = p; fb = q; }
            if (best >= 70f) return; WireHangs(a, fa, fb, hangs, i, true); howNow = HowSpan;
            float sag = 0.025f * best, attach = j.roadY + HeadClearM + HeadH + 0.35f + sag + 0.2f, top = attach + 0.45f;
            foreach (var P in new[] { fa, fb })
            {
                if (jPoles.Contains(P)) continue; var f3 = new Vector3(P.x, Ground(P) - FootSinkM, P.y);
                Box(new Vector3(P.x, (f3.y + top) * 0.5f, P.y), Vector3.right * (PoleW * 0.5f), Vector3.up * ((top - f3.y) * 0.5f), Vector3.forward * (PoleW * 0.5f), CellMetal, true); st.poles.Add((f3, top)); Claim(P, PoleW); jPoles.Add(P);
            }
            var wa = new Vector3(fa.x, attach, fa.y); var wb = new Vector3(fb.x, attach, fb.y); Wire(wa, wb, sag, 0.012f); st.spanWires++; OwnWires++;
            foreach (var h in hangs)
            {
                var on = Vector3.Lerp(wa, wb, h.t) + Vector3.down * (4f * sag * h.t * (1f - h.t)); float hangTop = on.y - 0.02f, headTop = on.y - 0.3f;
                Box(new Vector3(on.x, (hangTop + headTop) * 0.5f, on.z), Vector3.right * 0.02f, Vector3.up * ((hangTop - headTop) * 0.5f), Vector3.forward * 0.02f, CellBlack, true); EmitHead(new Vector3(on.x, headTop - HeadH * 0.5f, on.z), a, st);
            }
        }
        public static int OwnWires;
        /// <summary>The first clear foot beside the road on one side at each distance past the stop line, up to 24 m out.</summary>
        static void OwnFeet(Junction j, Approach a, int side, List<Vector2> into)
        {
            float edge = side > 0 ? a.inR + a.extraR : LeftEdge(a);
            for (float t = PrimaryM; t <= ViewFarM; t += 1.5f) for (float o = 1.0f + PoleW * 0.5f; o <= 24f; o += 1.2f)
            {
                var f = a.at + a.Right * (edge + side * (0.3f + o)) + a.u * t; if (!FootOk(f, 1.0f, PoleW * 0.5f) || Mathf.Abs(Ground(f) - a.roadY) > 4f || OnCurbRamp(j, f, PoleW * 0.5f)) continue; into.Add(f); break;
            }
        }
    }
}
