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
            if (OwnWire(j, i, st, false) || OwnArm(j, i, st) || OwnWire(j, i, st, true) || OwnPost(j, i, st)) return;
            if (OwnFails != null) OwnFails.Add($"junction {j.id} approach {i} edge {j.approaches[i].edge} '{mapNow.edges[j.approaches[i].edge].name}': {WhyNoFoot(j, i)}");
        }
        /// <summary>Two lanes or more and only one light in view (or none): two faces on a wire or an arm of the approach's own, before the posts that stand in for them. The next build's
        /// stop lines and lanes come from photographs; the corner wire was hung for the old ones and passed the new lanes by (57 approaches fell from two lights to one).</summary>
        static void OwnTwo(Junction j, int i, SignalTile st)
        {
            if (furnishView[i] >= 2 || j.approaches[i].lanesIn < 2) return; ownMin = 2;
            try { if (j.uptown ? OwnArm(j, i, st) || OwnWire(j, i, st, false) || OwnWire(j, i, st, true) : OwnWire(j, i, st, false) || OwnArm(j, i, st) || OwnWire(j, i, st, true)) OwnTwos++; } finally { ownMin = 1; }
        }
        static int ownMin = 1; public static int OwnTwos;
        /// <summary>A mast arm of the approach's own, from any clear foot its reach allows (the usual ones look at the corner only).</summary>
        static bool OwnArm(Junction j, int i, SignalTile st)
        {
            var a = j.approaches[i]; LaneOffsets(a, laneScratch); var off = new List<float>(laneScratch); Vector2 best = default; int bs = 0; float bd = float.MaxValue;
            for (int side = 1; side >= -1; side -= 2)
            {
                var F = new List<Vector2>(); OwnFeet(j, a, side, F, true, false);
                foreach (var f in F)
                {
                    float far = 0f; int n = 0; foreach (float o in off) { float d = (Vector2.Dot(f - a.at, a.Right) - o) * side; if (d < 0.8f || d > MaxArmM - 0.3f || !InCone(a, f - a.Right * side * d)) continue; n++; far = Mathf.Max(far, d); }
                    if (n >= ownMin && far + (side < 0 ? 2f : 0f) - 3f * n < bd) { bd = far + (side < 0 ? 2f : 0f) - 3f * n; best = f; bs = side; }
                }
            }
            if (bs == 0) return false; howNow = bs > 0 ? HowMast : HowMastLeft; if (!MastArm(j, a, best, st, bs)) return false; st.mastArms++; if (bs < 0) st.leftArms++; OwnArms++; return true;
        }
        /// <summary>The very last: a post with one face, 40 ft or more past the line and in the driver's view, 1.5 ft behind the pavement instead of 3.3 (Stallings Road, below the bridge
        /// of US 74: the ground there is one yard deep).</summary>
        static bool OwnPost(Junction j, int i, SignalTile st)
        {
            var a = j.approaches[i];
            for (int side = 1; side >= -1; side -= 2)
            {
                float edge = side > 0 ? a.inR + a.extraR : LeftEdge(a);
                for (float o = 0.45f; o <= 24f; o += 0.6f) for (float t = PrimaryM; t <= ViewFarM; t += 1f)
                {
                    var f = a.at + a.Right * (edge + side * (0.3f + o)) + a.u * t; if (!InCone(a, f) || !PostFootOk(j, a, f, 0.45f)) continue;
                    howNow = side > 0 ? HowPostFar : HowPostLeft; PostHead(a, f, st); st.postHeads++; OwnPosts++; return true;
                }
            }
            return false;
        }
        static bool OwnWire(Junction j, int i, SignalTile st, bool deep)
        {
            var a = j.approaches[i]; var A = new List<Vector2>(); var B = new List<Vector2>(); OwnFeet(j, a, 1, A, deep); OwnFeet(j, a, -1, B, deep); float mid = (a.inL + a.inR) * 0.5f;
            foreach (var p in jPoles) { float al = AlongOf(a, p); if (al < (deep ? ViewNearM : 4f) || al > ViewFarM + 10f) continue; if (Vector2.Dot(p - a.at, a.Right) > mid) A.Add(p); else B.Add(p); }
            float best = 200f; Vector2 fa = default, fb = default; var hangs = new List<(Vector2 p, float t, int app)>();
            foreach (var p in A) foreach (var q in B) { float span = Vector2.Distance(p, q); if (span < 10f || span >= 70f) continue; float cost = span + (jPoles.Contains(p) ? 0f : 12f) + (jPoles.Contains(q) ? 0f : 12f); if (cost >= best || WireHangs(a, p, q, null, i, true) < ownMin) continue; best = cost; fa = p; fb = q; }
            if (best >= 200f) return false; best = Vector2.Distance(fa, fb); WireHangs(a, fa, fb, hangs, i, true); howNow = HowSpan;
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
            return true;
        }
        /// <summary>The junctions whose poles stay where PC143 had them although one of them stands on the asphalt: without it an approach would lose its light (listed for PC145).</summary>
        static readonly Vector2[] oldFeet = { };
        static bool OldFeet(Junction j)
        {
            if (j != null) foreach (var p in oldFeet) if ((j.centre - p).sqrMagnitude < 900f) return true; return false;
        }
        public static int OwnWires, OwnArms, OwnPosts;
        /// <summary>The guard's list: the approaches that found neither (CityRefSpots.RunPolePlan sets it).</summary>
        public static List<string> OwnFails;
        /// <summary>The first clear foot beside the road on one side at each distance past the stop line, up to 24 m out; deep: up to three of them, 40 m out, and for a wire also beside the stop line
        /// (it runs to a far corner; its heads hang 40 ft or more past the line all the same).</summary>
        static void OwnFeet(Junction j, Approach a, int side, List<Vector2> into, bool deep = false, bool wire = true)
        {
            float edge = side > 0 ? a.inR + a.extraR : LeftEdge(a);
            for (float t = wire && deep ? ViewNearM : PrimaryM; t <= ViewFarM; t += 1.5f) { int got = 0; for (float o = 1.0f + PoleW * 0.5f; o <= (deep ? 40f : 24f); o += 1.2f)
            {
                var f = a.at + a.Right * (edge + side * (0.3f + o)) + a.u * t; if (!FootOk(f, 1.0f, PoleW * 0.5f) || Mathf.Abs(Ground(f) - a.roadY) > 4f || OnCurbRamp(j, f, PoleW * 0.5f)) continue; into.Add(f); if (!deep || ++got >= 3) break; o += 4f;
            } }
        }
    }
}
