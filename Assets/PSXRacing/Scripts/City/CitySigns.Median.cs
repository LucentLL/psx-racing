using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  THE SIGN ON A MEDIAN'S END (MEDIANS-1225). The street photo of East Brooklyn Village Avenue at South Caldwell Street, 2018: on the planted median's end, facing
    //  the traffic that crosses toward it, a white KEEP RIGHT sign (an arrow bending round a black wedge, 24 x 30 in) on a square steel post, a plain yellow diamond
    //  (18 in) under it, and nearer to the tip a white marker post with a yellow face, three feet high.
    //
    //  WHERE   a true round end of an island as CityMeshes.MedianSolid lays it, wide or planted (a narrow bare end slopes down instead: PSX_CITY_SLOPENOSE), at least
    //          2 ft of island between any edge of a sign and the kerb on every side, never on an end that lies inside a junction in front of its crosswalk.
    //  HIT     like every small sign of the city (CitySigns.Guide's breakaway posts): no collider, a car is neither stopped nor thrown by it.
    //  PSX_CITY_MEDIANSIGN=1 on (OFF by default until a sheet by day and by night is seen); OFF: nothing is read or drawn.
    // ======================================================================
    public static partial class CityMeshes
    {
        public static bool MedianSignOn = System.Environment.GetEnvironmentVariable("PSX_CITY_MEDIANSIGN") == "1";
        /// <summary>One median end with a sign: the marker post's foot, the sign's foot, the way its drivers look at it from (plan), the kerbed top's height.</summary>
        public struct MedianSignAt { public Vector3 marker, sign; public Vector2 look; public int edge; }
        static readonly Dictionary<long, List<MedianSignAt>> msSigns = new Dictionary<long, List<MedianSignAt>>();
        public static int MsgStood, MsgNarrow, MsgInside, MsgShort;
        const float MsgKeepM = 0.61f, MsgPlateHalf = 0.305f, MsgPostHalf = 0.13f, MsgMarkerBack = 0.95f, MsgSignBack = 1.75f, MsgLookM = 6f;

        /// <summary>The signs of the median ends laid in this tile (once: the signs are built after the roads of the same tile), or null.</summary>
        internal static List<MedianSignAt> TakeMedianSigns(int tx, int tz)
        {
            long key = ((long)tx << 32) ^ (uint)tz; if (!msSigns.TryGetValue(key, out var l)) return null; msSigns.Remove(key); return l;
        }

        /// <summary>The two ends of one island (stations a..b of the run).</summary>
        static void MsgEnds(CityMap map, Trims trims, MsRun R, int a, int b, Vector2 min, Vector2 max)
        {
            for (int d = 1; d >= -1; d -= 2)
            {
                int end = d > 0 ? a : b; if (!MsRounded(R, end, -d) || (d < 0 && MsCapped(R, b)) || SnSlopes(R, end, d)) continue; if (R.S[b] - R.S[a] < 6f) { MsgShort++; continue; }
                // the tile that lays the tip stands the sign
                var tip = 0.5f * (R.V(end, R.eA[end], 0f) + R.V(end, R.eB[end], 0f)); if (tip.x < min.x || tip.x >= max.x || tip.z < min.y || tip.z >= max.y) continue;
                bool At(float back, float half, out Vector3 p)
                {
                    float S = R.S[end] + d * back; int i = end; while (i + d >= a && i + d <= b && d * (R.S[i + d] - S) <= 0f) i += d; int j = Mathf.Clamp(i + d, a, b); float t = j == i ? 0f : Mathf.Clamp01((S - R.S[i]) / (R.S[j] - R.S[i]));
                    Vector3 A = Vector3.Lerp(R.V(i, R.eA[i], 0f), R.V(j, R.eA[j], 0f), t), B = Vector3.Lerp(R.V(i, R.eB[i], 0f), R.V(j, R.eB[j], 0f), t); p = 0.5f * (A + B); p.y += CurbH * Mathf.Lerp(R.k[i], R.k[j], t);
                    // the round end takes some of the width away: a circle of half the width (3 m at the most) round the tip
                    float w = new Vector2(B.x - A.x, B.z - A.z).magnitude, r = Mathf.Min(0.5f * w, MsNoseM), hw = back >= r ? 0.5f * w : 0.5f * w - r + Mathf.Sqrt(Mathf.Max(0f, r * r - (r - back) * (r - back)));
                    return R.k[i] > 0.9f && hw - CurbNoseOut >= half + MsgKeepM;
                }
                // back from the tip until both stand 2 ft inside the kerb (a pointed end is narrow at first), no farther than MsgLookM
                float at = 0f; Vector3 m = default, s = default; bool ok = false; for (; at <= MsgLookM && !ok; at += 0.5f) ok = R.S[b] - R.S[a] > 2f * (MsgSignBack + at) && At(MsgMarkerBack + at, MsgPostHalf, out m) && At(MsgSignBack + at, MsgPlateHalf, out s); if (!ok) { MsgNarrow++; continue; }
                // the traffic that meets this end: at the run's start the carriageway the run is read along, at its far end the other one
                var way = new Vector2(s.x - m.x, s.z - m.z); if (way.sqrMagnitude < 1e-4f) continue; way.Normalize(); int ei = d > 0 ? R.e[end] : R.tw[end]; if (ei < 0) continue; var e = map.edges[ei]; float arc = d > 0 ? R.s[end] : R.ts[end]; var tr = e.TangentAt(arc); if (Vector2.Dot(tr, way) < 0.7f) continue;
                // in front of its crosswalk: that end is still inside the junction, no sign on it
                int node = e.a; float out0 = arc; if (map.nodeEdges[node].Count >= 3 && CitySignals.CpFar(e, node) > out0 + 1f) { MsgInside++; continue; }
                long key = ((long)Mathf.FloorToInt(min.x / TileSize + 0.5f) << 32) ^ (uint)Mathf.FloorToInt(min.y / TileSize + 0.5f); if (!msSigns.TryGetValue(key, out var l)) { if (msSigns.Count > 256) msSigns.Clear(); msSigns[key] = l = new List<MedianSignAt>(); }
                l.Add(new MedianSignAt { marker = m, sign = s, look = -way, edge = ei }); MsgStood++;
            }
        }
    }

    public static partial class CitySigns
    {
        /// <summary>The tile's median ends (after every other sign: what stands already stays, the median's sign gives way).</summary>
        static int MedianSigns(CityMeshes.TileMeshes tm, RoadsideOccupancy occ, int tx, int tz)
        {
            var l = CityMeshes.MedianSignOn ? CityMeshes.TakeMedianSigns(tx, tz) : null; if (l == null) return 0; int n = 0;
            foreach (var q in l)
            {
                var p = new Vector2(q.sign.x, q.sign.z); if ((occ.At(p) & (byte)(RoadsideOccupancy.Building | RoadsideOccupancy.Other)) != 0 || !OffPoles(p, p, 0.4f)) continue;
                KeepRight(q); foreach (var f in new[] { p, new Vector2(q.marker.x, q.marker.z) }) occ.MarkCapsule(f, f, 0.6f + RoadsideOccupancy.CellPadM, RoadsideOccupancy.Other); n++;
            }
            return n;
        }

        static void KeepRight(in CityMeshes.MedianSignAt q)
        {
            Vector3 up = Vector3.up, n = new Vector3(q.look.x, 0f, q.look.y).normalized, r = Vector3.Cross(n, up).normalized;   // r: the driver's right
            const float hw = 0.305f, hh = 0.381f, foot = 2.06f, post = 0.026f, thick = 0.006f, dia = 0.323f;
            // the post, square steel tube, into the ground
            float head = foot + 2f * hh - 0.04f; GBox(q.sign + up * (0.5f * (head - 0.3f)) - n * (post + thick), r, up, n, post, 0.5f * (head + 0.3f), post, CityGuideFont.Galv, true);
            // the plate: white, its symbol black
            var c = q.sign + up * (foot + hh); GBox(c - n * (0.5f * thick), r, up, n, hw, hh, 0.5f * thick, CityGuideFont.Alum, false); GQuadAt(c - r * hw + up * hh, c + r * hw + up * hh, c + r * hw - up * hh, c - r * hw - up * hh, n, CityGuideFont.SolidWhite);
            bool was = legendLead; legendLead = true; Vector3 P(float x, float y) => c + n * 0.002f + r * (x * hw) + up * (y * hh);
            void Ink(Vector3 a, Vector3 b, Vector3 e, Vector3 f) => GQuadAt(a, b, e, f, n, CityGuideFont.SolidBlack);
            Ink(P(-0.76f, 0.68f), P(-0.14f, 0.68f), P(-0.32f, -0.07f), P(-0.56f, -0.07f));                         // the wedge: the median itself
            float[] ax = { 0.03f, 0.05f, 0.13f, 0.27f, 0.37f, 0.39f }, ay = { -0.74f, -0.48f, -0.22f, 0.04f, 0.24f, 0.36f }; const float hs = 0.155f;   // the arrow's shaft, bottom to head
            for (int i = 0; i + 1 < ax.Length; i++) Ink(P(ax[i + 1] - hs, ay[i + 1]), P(ax[i + 1] + hs, ay[i + 1]), P(ax[i] + hs, ay[i]), P(ax[i] - hs, ay[i]));
            Ink(P(0.39f, 0.88f), P(0.82f, 0.30f), P(0.39f, 0.36f), P(-0.04f, 0.30f));                                // its head
            const float rim = 0.02f; float ix = 1f - 0.035f / hw, iy = 1f - 0.035f / hh, jx = ix + rim / hw, jy = iy + rim / hh;                              // the thin black border
            Ink(P(-jx, jy), P(jx, jy), P(ix, iy), P(-ix, iy)); Ink(P(jx, jy), P(jx, -jy), P(ix, -iy), P(ix, iy)); Ink(P(jx, -jy), P(-jx, -jy), P(-ix, -iy), P(ix, -iy)); Ink(P(-jx, -jy), P(-jx, jy), P(-ix, iy), P(-ix, -iy));
            legendLead = was;
            // the yellow diamond under it
            var y = q.sign + up * (foot - 0.02f - dia) + n * 0.024f; UvRect(CityGuideFont.SolidYellow, out float u0, out float v0, out float u1, out float v1); float um = 0.5f * (u0 + u1), vm = 0.5f * (v0 + v1);
            GQuadUV(y + up * dia, y + r * dia, y - up * dia, y - r * dia, n, new Vector2(um, v0), new Vector2(u1, vm), new Vector2(um, v1), new Vector2(u0, vm)); PlateBack(y, r, n, dia, dia, true);
            // the marker post: a white panel three feet high with a yellow face, a little to the left of the sign's post so that neither hides the other
            var k = q.marker - r * 0.12f; GBox(k + up * 0.5f, r, up, n, 0.125f, 0.46f, 0.03f, CityGuideFont.SolidWhite, true); GBox(k - up * 0.06f, r, up, n, 0.05f, 0.12f, 0.03f, CityGuideFont.Galv, true);
            var g = k + up * 0.52f + n * 0.031f; legendLead = true; GQuadAt(g - r * 0.095f + up * 0.36f, g + r * 0.095f + up * 0.36f, g + r * 0.095f - up * 0.36f, g - r * 0.095f - up * 0.36f, n, CityGuideFont.SolidYellow); legendLead = was;
        }
    }
}
