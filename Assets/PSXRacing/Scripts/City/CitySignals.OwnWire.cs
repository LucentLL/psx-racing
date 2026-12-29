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
        /// Only with the foot rule on (PSX_CITY_POLEFOOT).
        /// </summary>
        static void OwnWire(Junction j, int i, SignalTile st)
        {
            if (KeptArm(j, i, st) || ArmRead(j, i, st) || OwnWire(j, i, st, false) || OwnArm(j, i, st) || OwnWire(j, i, st, true)) return; ownAny = true; try { if (OwnWire(j, i, st, true)) return; } finally { ownAny = false; }
            if (OwnPost(j, i, st)) return;
            if (OwnFails != null) OwnFails.Add($"junction {j.id} approach {i} edge {j.approaches[i].edge} '{mapNow.edges[j.approaches[i].edge].name}': {WhyNoFoot(j, i)}");
        }
        /// <summary>By name: the arm's pole stands where PC143 has it and the arm reaches as far as the lane has moved (plan t38: South Tryon Street at Bland Street, 4 ft; no other foot is free there). at: the stop line.</summary>
        static readonly (Vector2 at, Vector2 foot)[] keptArms = { (new Vector2(-3378.5f, 3652.0f), new Vector2(-3356.34f, 3649.88f)) };
        static bool KeptArm(Junction j, int i, SignalTile st)
        {
            var a = j.approaches[i];
            foreach (var q in keptArms) if ((a.at - q.at).sqrMagnitude < 9f && FootOk(q.foot, 1.0f, PoleW * 0.5f)) { howNow = HowMast; if (!MastArm(j, a, q.foot, st, 1)) continue; st.mastArms++; OwnArms++; return true; }
            return false;
        }
        /// <summary>Two lanes or more and, after the corner wire, the arms and the supplements, still only one light in view (or none): two faces on a wire or an arm of the approach's own. The next
        /// build's stop lines and lanes come from photographs; the corner wire was hung for the old ones and passed the new lanes by (49 such approaches fell from two lights to one).
        /// The approach's heads on the corner wire go, so none hangs in front of another; a wire left without a head goes too.</summary>
        /// <summary>PSX_CITY_OWNTWO=0: no wire or arm for the second light (the last light of an approach is kept all the same).</summary>
        static readonly bool OwnTwoOn = System.Environment.GetEnvironmentVariable("PSX_CITY_OWNTWO") != "0";
        static bool OwnTwo(Junction j, int i, SignalTile st)
        {
            if (!OwnTwoOn) return false; ownMin = 2; try { if (j.uptown ? OwnArm(j, i, st) || OwnWire(j, i, st, false) || OwnWire(j, i, st, true) : OwnWire(j, i, st, false) || OwnArm(j, i, st) || OwnWire(j, i, st, true)) { OwnTwos++; return true; } return false; } finally { ownMin = 1; }
        }
        /// <summary>Where the tile's signals stood before an approach's supplements, to take them off again.</summary>
        sealed class Mark
        {
            int nv, nt, nl, nlt, nh, heads, poles, boxes, jp, arms, left, pole, post, h, v; byte how; float far; bool near; int[] used; byte[] occ;
            public static Mark Take(int i, SignalTile st) => new Mark { nv = vs.Count, nt = tris.Count, nl = lv.Count, nlt = lt.Count, nh = haloCentres.Count, heads = st.heads.Count, poles = st.poles.Count, boxes = st.postBoxes.Count, jp = jPoles.Count,
                arms = st.mastArms, left = st.leftArms, pole = st.poleHeads, post = st.postHeads, h = furnishHeads[i], v = furnishView[i], how = furnishHow[i], far = furnishFar[i], near = furnishNear[i], used = new List<int>(poleUsed).ToArray(), occ = occNow != null ? (byte[])occNow.bits.Clone() : null };
            static void Cut<T>(List<T> l, int n) { if (l.Count > n) l.RemoveRange(n, l.Count - n); }
            public void Back(int i, SignalTile st)
            {
                Cut(vs, nv); Cut(ns, nv); Cut(uvs, nv); Cut(wire, nv); Cut(cols, nv); Cut(tris, nt); Cut(lv, nl); Cut(ln, nl); Cut(luv, nl); Cut(lt, nlt); Cut(haloCentres, nh); Cut(haloLens, nh); Cut(haloYaw, nh);
                Cut(st.heads, heads); Cut(st.poles, poles); Cut(st.postBoxes, boxes); st.postPoles.RemoveWhere(k => k >= poles); Cut(jPoles, jp); poleUsed.Clear(); poleUsed.UnionWith(used); st.mastArms = arms; st.leftArms = left; st.poleHeads = pole; st.postHeads = post;
                furnishHeads[i] = h; furnishView[i] = v; furnishHow[i] = how; furnishFar[i] = far; furnishNear[i] = near; if (occ != null) System.Array.Copy(occ, occNow.bits, occ.Length); OwnBack++;
            }
        }
        /// <summary>The junction's wire between its far corners, held back until all its approaches have their lights.</summary>
        sealed class CornerWire { public Vector2 A, B; public float sag, attach, top; public List<(Vector2 p, float t, int app)> hangs; }
        static CornerWire cornerNow; static bool headCounted;
        /// <summary>The junction's wires: 0 the corner wire, 1 a set-back one, 2 an approach's own.</summary>
        static readonly List<(Vector2 a, Vector2 b, int kind)> jWires = new List<(Vector2, Vector2, int)>();
        const float WiresApartM = 5f;
        /// <summary>Two wires side by side: the same way within 20 degrees, and nearer than 5 m somewhere along both.</summary>
        static bool SideBySide(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
        {
            var u = (b - a).normalized; var v = (d - c).normalized; if (Mathf.Abs(Vector2.Dot(u, v)) < 0.94f) return false; float L = (d - c).magnitude, M = (b - a).magnitude;
            for (int k = 0; k <= 8; k++) { var p = a + u * (M * k / 8f); float s = Vector2.Dot(p - c, v); if (s < 0f || s > L) continue; if ((c + v * s - p).magnitude < WiresApartM) return true; } return false;
        }
        /// <summary>May the approach's own wire hang from p to q? 0 no, 1 yes, 2 yes on a wire of the junction's own that is there already, 3 yes in place of the corner wire (it carries that one's heads too).</summary>
        static int OwnMay(Junction j, int i, Vector2 p, Vector2 q)
        {
            int res = 1; if (ownAny) return res;   // (the last light of an approach: also beside another wire)
            foreach (var w in jWires)
            {
                bool same = (w.a - p).sqrMagnitude < 0.25f && (w.b - q).sqrMagnitude < 0.25f || (w.a - q).sqrMagnitude < 0.25f && (w.b - p).sqrMagnitude < 0.25f; if (!same && !SideBySide(p, q, w.a, w.b)) continue;
                if (w.kind == 2 && same) { res = 2; continue; } if (w.kind != 0 || cornerNow == null) return 0;
                // (beside the corner wire: only when that one has no other approach's head left, or this one shows them as many)
                for (int k = 0; k < j.approaches.Count; k++) { if (k == i) continue; int has = 0, seen = 0; foreach (var h in cornerNow.hangs) if (h.app == k) { has++; if (Seen(j.approaches[k], h.p)) seen++; } if (has > 0 && WireHangs(j.approaches[k], p, q, null, k, true) < Mathf.Max(1, seen)) return 0; } res = 3;
            }
            float span = (q - p).magnitude; for (float s = 2f; s < span - 2f; s += 3f) if (!mapNow.FootprintClear(Vector2.Lerp(p, q, s / span), 0.3f)) return 0; return res;
        }
        /// <summary>A face for this approach, in its view, already hangs within 2 ft of the same line of sight: another behind or before it is no second light.</summary>
        static bool HeadBefore(Approach a, Vector2 p, SignalTile st)
        {
            float x = Vector2.Dot(p - a.at, a.Right); foreach (var h in st.heads) { var q = new Vector2(h.pos.x, h.pos.z); if (Vector2.Dot(h.face, a.u) < -0.94f && Seen(a, q) && h.pos.y > a.roadY + 4.4f && Mathf.Abs(Vector2.Dot(q - a.at, a.Right) - x) < 0.6f) return true; } return false;
        }
        static bool Seen(Approach a, Vector2 p) => InCone(a, p) && (!PrimaryOn || AlongOf(a, p) >= PrimaryM - 0.3f);
        /// <summary>Takes an approach's heads (all: every approach's) off the corner wire.</summary>
        static void OffCorner(Junction j, int i, bool all)
        {
            if (cornerNow == null) return; for (int k = cornerNow.hangs.Count - 1; k >= 0; k--) { var h = cornerNow.hangs[k]; if (!all && h.app != i) continue; furnishHeads[h.app]--; if (Seen(j.approaches[h.app], h.p)) furnishView[h.app]--; cornerNow.hangs.RemoveAt(k); }
            if (cornerNow.hangs.Count == 0) jWires.RemoveAll(w => w.kind == 0);
        }
        /// <summary>The junction is through: its corner wire with the heads still on it, each of its poles if something hangs there.</summary>
        static void CornerWireNow(Junction j, SignalTile st)
        {
            var W = cornerNow; cornerNow = null; if (W == null) return; bool wire = W.hangs.Count > 0;
            foreach (var P in new[] { W.A, W.B })
            {
                int at = jPoles.IndexOf(P); bool used = wire; foreach (int k in poleUsed) used |= k / 64 == at; foreach (var w in jWires) used |= w.kind != 0 && (w.a == P || w.b == P); if (!used) { OwnBare++; continue; }
                var f3 = new Vector3(P.x, Ground(P) - FootSinkM, P.y); WirePole(P, f3.y, W.top); st.poles.Add((f3, W.top));
            }
            if (!wire) { OwnGone++; return; }
            var wa = new Vector3(W.A.x, W.attach, W.A.y); var wb = new Vector3(W.B.x, W.attach, W.B.y); Wire(wa, wb, W.sag, 0.012f); headCounted = true; try { HangHeads(j, wa, wb, W.sag, W.hangs, st); } finally { headCounted = false; } LogWire(j, "corner", W.A, W.B, W.hangs);
        }
        static void HangHeads(Junction j, Vector3 wa, Vector3 wb, float sag, List<(Vector2 p, float t, int app)> hangs, SignalTile st)
        {
            foreach (var h in hangs)
            {
                var on = Vector3.Lerp(wa, wb, h.t) + Vector3.down * (4f * sag * h.t * (1f - h.t)); float hangTop = on.y - 0.02f, headTop = on.y - 0.3f;
                Box(new Vector3(on.x, (hangTop + headTop) * 0.5f, on.z), Vector3.right * 0.02f, Vector3.up * ((hangTop - headTop) * 0.5f), Vector3.forward * 0.02f, CellBlack, true); EmitHead(new Vector3(on.x, headTop - HeadH * 0.5f, on.z), j.approaches[h.app], st);
            }
        }
        /// <summary>Tools: every wire as it hangs in the end (CityRefSpots.RunPolePlan sets the list).</summary>
        public static List<string> WireLog; public static int OwnGone, OwnBare, OwnBack;
        static void LogWire(Junction j, string kind, Vector2 a, Vector2 b, List<(Vector2 p, float t, int app)> hangs)
        {
            if (WireLog == null) return; var n = new SortedDictionary<int, int>(); foreach (var h in hangs) { n.TryGetValue(h.app, out int c); n[h.app] = c + 1; } var sb = new System.Text.StringBuilder(); foreach (var q in n) sb.Append(q.Key).Append(':').Append(q.Value).Append(' ');
            WireLog.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0}\t{1}\t{2:0.00}\t{3:0.00}\t{4:0.00}\t{5:0.00}\t{6}\t{7}", j.id, kind, a.x, a.y, b.x, b.y, sb.ToString().Trim(), j.uptown ? 1 : 0));
        }
        static int ownMin = 1; static bool ownAny; public static int OwnTwos;
        /// <summary>(MEDIANS, 12-29) Uptown, at a place read off the photo: an arm with two lights goes before a wire (Good Samaritan Way: four poles with one long arm each).</summary>
        static bool ArmRead(Junction j, int i, SignalTile st) { if (!j.uptown || !CityMeshes.PpZoneAt(j.centre)) return false; int was = ownMin; ownMin = 2; try { return OwnArm(j, i, st); } finally { ownMin = was; } }
        /// <summary>A mast arm of the approach's own, from any clear foot its reach allows (the usual ones look at the corner only).</summary>
        static bool OwnArm(Junction j, int i, SignalTile st)
        {
            var a = j.approaches[i]; LaneOffsets(a, laneScratch); var off = new List<float>(laneScratch); Vector2 best = default; int bs = 0; float bd = float.MaxValue; float most = CityMeshes.PpZoneAt(a.at) ? ReadArmM : MaxArmM;   // (MEDIANS, 12-29) at a place read off the photo an arm goes before a wire: Good Samaritan Way has four poles with one long arm each
            for (int side = 1; side >= -1; side -= 2)
            {
                var F = new List<Vector2>(); OwnFeet(j, a, side, F, true, false);
                foreach (var f in F)
                {
                    float far = 0f; int n = 0; foreach (float o in off) { float d = (Vector2.Dot(f - a.at, a.Right) - o) * side; if (d < 0.8f || d > most - 0.3f || !InCone(a, f - a.Right * side * d)) continue; n++; far = Mathf.Max(far, d); }
                    if (n >= ownMin && far + (side < 0 ? 2f : 0f) - 3f * n < bd) { bd = far + (side < 0 ? 2f : 0f) - 3f * n; best = f; bs = side; }
                }
            }
            if (bs == 0) return false; howNow = bs > 0 ? HowMast : HowMastLeft; OffCorner(j, i, false); if (!MastArm(j, a, best, st, bs)) return false; st.mastArms++; if (WireLog != null) WireLog.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0}\town arm\t{1:0.00}\t{2:0.00}\t{3:0.00}\t{4:0.00}\t{5}:2\t{6}", j.id, best.x, best.y, best.x - bs * a.Right.x * (Vector2.Dot(best - a.at, a.Right) * bs - (bs > 0 ? a.inL : -a.inR)), best.y - bs * a.Right.y * (Vector2.Dot(best - a.at, a.Right) * bs - (bs > 0 ? a.inL : -a.inR)), i, j.uptown ? 1 : 0)); if (bs < 0) st.leftArms++; OwnArms++; return true;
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
            float best = 200f; int how = 0; Vector2 fa = default, fb = default; var hangs = new List<(Vector2 p, float t, int app)>();
            foreach (var p in A) foreach (var q in B) { float span = Vector2.Distance(p, q); if (span < 10f || span >= 70f) continue; float cost = span + (jPoles.Contains(p) ? 0f : 12f) + (jPoles.Contains(q) ? 0f : 12f); if (cost >= best || WireHangs(a, p, q, null, i, true) < ownMin) continue; int may = OwnMay(j, i, p, q); if (may == 0 || may == 3 && (cost += 6f) >= best) continue; how = may; best = cost; fa = p; fb = q; }
            if (best >= 200f) return false; best = Vector2.Distance(fa, fb); WireHangs(a, fa, fb, hangs, i, true); howNow = HowSpan; if (how == 3) for (int k = 0; k < j.approaches.Count; k++) if (k != i && cornerNow.hangs.Exists(h => h.app == k)) WireHangs(j.approaches[k], fa, fb, hangs, k, true); OffCorner(j, i, how == 3);
            hangs.RemoveAll(h => h.app == i && HeadBefore(a, h.p, st));
            float sag = 0.025f * best, attach = j.roadY + HeadClearM + HeadH + 0.35f + sag + 0.2f, top = attach + 0.45f;
            foreach (var P in new[] { fa, fb })
            {
                if (jPoles.Contains(P)) continue; var f3 = new Vector3(P.x, Ground(P) - FootSinkM, P.y);
                WirePole(P, f3.y, top); st.poles.Add((f3, top)); Claim(P, PoleW); jPoles.Add(P);
            }
            var wa = new Vector3(fa.x, attach, fa.y); var wb = new Vector3(fb.x, attach, fb.y); if (how != 2) { Wire(wa, wb, sag, 0.012f); st.spanWires++; OwnWires++; jWires.Add((fa, fb, 2)); } else OwnShared++; LogWire(j, how == 2 ? "own shared" : "own", fa, fb, hangs); HangHeads(j, wa, wb, sag, hangs, st);
            return true;
        }
        /// <summary>The junctions whose poles stay where PC143 had them although one of them stands on the asphalt: without it an approach would lose its light (listed for PC145).</summary>
        static readonly Vector2[] oldFeet = { };
        static bool OldFeet(Junction j)
        {
            if (j != null) foreach (var p in oldFeet) if ((j.centre - p).sqrMagnitude < 900f) return true; return false;
        }
        public static int OwnWires, OwnArms, OwnPosts, OwnShared;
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
