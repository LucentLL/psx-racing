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
            new Vector2(4758.2f, 1034.3f), new Vector2(5638.9f, -199.9f), new Vector2(-13875.9f, 7234.1f), new Vector2(-13847.3f, 7221.0f), new Vector2(-4110.4f, 4462.6f), new Vector2(-2959.0f, 6319.7f), new Vector2(-2957.1f, 6316.6f), new Vector2(-875.3f, 4001.4f),
            new Vector2(7935.8f, -3377.1f), new Vector2(8198.3f, -3740f), new Vector2(8440.1f, -4083.3f), new Vector2(14132.3f, -11007.3f), new Vector2(14221.3f, -11108.8f), new Vector2(16849.4f, -13803.4f), new Vector2(14120.5f, 2911.1f), new Vector2(-5024.4f, 8244.9f),
            new Vector2(6566.2f, -1449.4f), new Vector2(6828.1f, -1937.8f), new Vector2(6850.5f, -1984.8f), new Vector2(6977.9f, -2233.8f), new Vector2(7002.3f, -2275f), new Vector2(7563.7f, -2942.8f), new Vector2(7670.9f, -3064f), new Vector2(7882.2f, -3306.6f),
            new Vector2(7906.4f, -3330f), new Vector2(8154.4f, -3679.1f), new Vector2(8187.2f, -3724.7f), new Vector2(8251.2f, -3813.3f), new Vector2(8433.3f, -4064.1f), new Vector2(8712.2f, -4454.1f), new Vector2(8837.3f, -4629.4f), new Vector2(9053.6f, -4929.4f),
            new Vector2(9122.3f, -5024.8f), new Vector2(9374.8f, -5377.7f), new Vector2(10870f, -7263f), new Vector2(10914.1f, -7316.6f), new Vector2(11129.4f, -7564.3f), new Vector2(11165.5f, -7605.8f), new Vector2(11663.6f, -8176.9f), new Vector2(11684.5f, -8200.9f),
            new Vector2(11801.9f, -8335.5f), new Vector2(11844.9f, -8384.9f), new Vector2(-1765.4f, 2350f), new Vector2(-13449.9f, -17472.3f), new Vector2(-6270.1f, -558.5f), new Vector2(-6262.1f, -589f), new Vector2(-4457.3f, 27147.8f), new Vector2(-2742.1f, 13801.8f),
            new Vector2(-2699.8f, 18170.4f), new Vector2(-2651.8f, 9685.1f), new Vector2(-19515.9f, 8035.7f), new Vector2(-3407.2f, 9613f), new Vector2(-2589.9f, 9803.6f), new Vector2(-2533.9f, 9815.9f), new Vector2(6691.7f, 16422.7f), new Vector2(6710.5f, 16490.2f),
            new Vector2(14208.1f, 27598.8f), new Vector2(12630f, -9278.6f), new Vector2(14058.1f, -10915.4f), new Vector2(14848.8f, -11831.3f), new Vector2(14864.8f, -11841f), new Vector2(14960.1f, -11954.6f), new Vector2(15094.6f, -12110.1f), new Vector2(15225.9f, -12260.9f),
            new Vector2(15271.4f, -12312.6f), new Vector2(15625.7f, -12706.4f), new Vector2(15654.8f, -12734.7f), new Vector2(15897.3f, -12952.5f), new Vector2(16143.7f, -13176.8f), new Vector2(16158.5f, -13186.5f), new Vector2(16340.9f, -13349.9f), new Vector2(16378.6f, -13383f),
            new Vector2(16406.1f, -13411.3f), new Vector2(16565.1f, -13549.2f), new Vector2(16683f, -13653.8f), new Vector2(16731.3f, -13697.7f), new Vector2(17210.5f, -14126.1f), new Vector2(17581.6f, -14458.2f), new Vector2(17779.5f, -14633.9f), new Vector2(17862.9f, -14710.3f),
            new Vector2(19307.2f, -15999.7f), new Vector2(-2781.2f, 18209.5f), new Vector2(-17151.5f, 6738.1f) };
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
