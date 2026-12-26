using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  A BARRIER'S FREE END IS CLOSED (12-25; PSX_CITY_BARENDS = 1 / 0: it shapes baked tiles).
    //  The builder leaves the end face out where it expects the next piece to go on (EmitBarrier, capA / capB). Where no next piece stands, the
    //  concrete is a hollow box open to the coming cars: a car drives INTO it and the box's top pushes it out upward, 10 m/s in one step
    //  (the four ends below on PC143's tiles, 400 cars head-on, 60 to 130 mph: 69 over 3 ft, 20 on the roof, the highest 104 ft; closed: none, 1.6 ft).
    //  By name: only the free ends that stand in front of a race's coming cars, each looked at from above and from the driver's seat.
    //  A face goes in only where this tile's barrier really is open there: both sides end, nothing goes on in front of it, no face yet.
    // ======================================================================
    public static partial class CityMeshes
    {
        public static bool BarrierEndsOn = System.Environment.GetEnvironmentVariable("PSX_CITY_BARENDS") != "0";
        public static int BarrierEndsClosed;
        /// <summary>The middle of each open end, world plan (all on East Independence Expressway).</summary>
        static readonly Vector2[] barEndAt = { new Vector2(5493.5f, 22.5f), new Vector2(2434.3f, 2051.2f), new Vector2(4012.9f, 1773.9f), new Vector2(4611.8f, 1204.7f), new Vector2(-696.3f, 3903.7f),
            new Vector2(4758.2f, 1034.3f), new Vector2(5638.9f, -199.9f), new Vector2(-13875.9f, 7234.1f), new Vector2(-13847.3f, 7221.0f), new Vector2(-4110.4f, 4462.6f), new Vector2(-2959.0f, 6319.7f), new Vector2(-2957.1f, 6316.6f), new Vector2(-875.3f, 4001.4f) };
        const float BeNearM = 0.8f, BeSameM = 0.02f, BeOnM = 0.6f;

        /// <summary>One upright edge of the barrier: its place, foot and top, and the way its walls run from it.</summary>
        sealed class BeColumn { public Vector2 p; public float y0 = 1e9f, y1 = -1e9f; public Vector2 back; public bool open = true; }

        static void CloseBarrierEnds(TileMeshes tm)
        {
            if (!BarrierEndsOn) return;
            var bk = barrierBucket; if (bk.v.Count == 0) return;
            foreach (var w in barEndAt)
            {
                var at = new Vector2(w.x - tm.origin.x, w.y - tm.origin.z); var cs = new List<BeColumn>(); var V = bk.v; var T = bk.t;
                for (int i = 0; i + 2 < T.Count; i += 3)
                {
                    Vector3 a = V[T[i]], b = V[T[i + 1]], c = V[T[i + 2]];
                    if (Mathf.Min(BeFar(a, at), Mathf.Min(BeFar(b, at), BeFar(c, at))) > BeNearM) continue;
                    var n = Vector3.Cross(b - a, c - a); if (n.sqrMagnitude < 1e-10f || Mathf.Abs(n.normalized.y) > 0.5f) continue;
                    BeEdge(cs, at, a, b, c); BeEdge(cs, at, b, c, a); BeEdge(cs, at, c, a, b);
                }
                BeColumn A = null, B = null; float best = BeNearM;
                for (int i = 0; i < cs.Count; i++)
                    for (int j = i + 1; j < cs.Count; j++)
                    {
                        BeColumn p = cs[i], q = cs[j]; float wide = (p.p - q.p).magnitude, off = ((p.p + q.p) * 0.5f - at).magnitude;
                        if (!p.open || !q.open || wide < 0.3f || wide > 0.7f || off > best || Vector2.Dot(p.back, q.back) < 0.9f) continue;
                        if (Mathf.Abs(Vector2.Dot((p.p - q.p) / wide, p.back)) > 0.5f) continue;   // (side by side, not one behind the other)
                        best = off; A = p; B = q;
                    }
                if (A == null) continue;
                Vector2 mid = (A.p + B.p) * 0.5f, outw = -(A.back + B.back).normalized; bool on = false;
                for (int i = 0; i < V.Count && !on; i++) { var d = new Vector2(V[i].x, V[i].z) - mid; on = Vector2.Dot(d, outw) > 0.05f && d.magnitude < BeOnM && Mathf.Abs(V[i].y - A.y0) < 2f && !BeAt(V[i], A) && !BeAt(V[i], B); }
                if (on) continue;   // (the next piece joins here: a face inside the joint stops cars dead)
                // the concrete lies on it as on the barrier's two sides (EmitBarrierCore): as many texels to the metre, foot and top on the same rows
                bk.WallSloped(new Vector3(A.p.x, 0f, A.p.y), new Vector3(B.p.x, 0f, B.p.y), A.y0, A.y1, B.y0, B.y1, outw, 0f, (A.p - B.p).magnitude / RoadVTile, 0.3f, 0.45f);
                BarrierEndsClosed++;
                Debug.Log($"[City] barrier end closed at {w.x:0.0} {w.y:0.0}: {(A.p - B.p).magnitude:0.00} m wide, {A.y1 - A.y0:0.00} m high");
            }
        }

        static float BeFar(Vector3 v, Vector2 at) => new Vector2(v.x - at.x, v.z - at.y).magnitude;
        static bool BeAt(Vector3 v, BeColumn c) => new Vector2(v.x - c.p.x, v.z - c.p.y).magnitude < BeSameM;

        /// <summary>The triangle's edge a-b, if it is upright: its column, and the way the wall runs from it (to c).</summary>
        static void BeEdge(List<BeColumn> cs, Vector2 at, Vector3 a, Vector3 b, Vector3 c)
        {
            var p = new Vector2(a.x, a.z); if ((p - new Vector2(b.x, b.z)).magnitude > 0.2f || Mathf.Abs(a.y - b.y) < 0.35f || (p - at).magnitude > BeNearM) return;
            BeColumn k = null; foreach (var q in cs) if ((q.p - p).magnitude < BeSameM) { k = q; break; }
            var d = new Vector2(c.x, c.z) - p; if (d.magnitude < 0.05f) return; d.Normalize();
            if (k == null) cs.Add(k = new BeColumn { p = p, back = d }); else if (Vector2.Dot(k.back, d) < 0.9f) k.open = false;
            k.y0 = Mathf.Min(k.y0, Mathf.Min(a.y, b.y)); k.y1 = Mathf.Max(k.y1, Mathf.Max(a.y, b.y));
        }
    }
}
