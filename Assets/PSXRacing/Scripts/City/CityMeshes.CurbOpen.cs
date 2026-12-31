using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    public static partial class CityMeshes
    {
        // ==================================================================
        //  CURB OPENINGS SEEN IN THE OVERHEAD PHOTOS (2026-12-26)
        //
        //  Where a driveway or a small street that the map lacks meets a road, the curb ran on and grass lay across the way in. The list
        //  Resources/charlotte_curbopen.bytes ("COPN" v1; read off photos, staged like the lane plan) says where the curb is open:
        //  four-cornered patches in map meters, a few meters of curb each, from just inside the curb to the depth of the paving behind it.
        //  Each is an entrance's apron (curb down to the lip, the sidewalk carried across, paving to its depth). No file: nothing changes.
        // ==================================================================
        public static int CurbOpenings;   // patches laid
        public static int CurbShutWays;   // ways to parking lots left out where the curb is closed
        static Dictionary<long, List<int>> copnIn; static readonly List<Vector2[]> copnQuads = new List<Vector2[]>(), copnBlack = new List<Vector2[]>();

        // an entry of kind 2: the photo shows a closed curb here, the entrances and driveways the map's data put in this patch are left out
        static List<Vector2[]> copnShut; static List<Vector2[]> copnFile; static List<bool> copnFileBlack;
        // an entry of kind 3 (GROUND 12-30): a street without a piece of its own joins here: the curb is down and the asphalt goes through, no concrete lip, no gutter plate and no sidewalk across.
        // PSX_CITY_STREETOPEN=1; off: such an entry is laid as kind 1 (an apron whose paving is asphalt)
        public static readonly bool StreetOpenOn = System.Environment.GetEnvironmentVariable("PSX_CITY_STREETOPEN") == "1";
        // PSX_CITY_SHUTWAYS=1: where an entry of kind 2 closes the curb the game does not pave a way to the parking lot behind it either (LotEntCorridor); off: as before, the way lay in the grass up to the closed curb
        public static readonly bool ShutWaysOn = System.Environment.GetEnvironmentVariable("PSX_CITY_SHUTWAYS") == "1";
        static readonly List<Vector2[]> copnStreet = new List<Vector2[]>();
        static void CurbOpenLoad()
        {
            if (copnShut != null) return; copnShut = new List<Vector2[]>(); copnFile = new List<Vector2[]>(); copnFileBlack = new List<bool>();
            var ta = Resources.Load<TextAsset>("charlotte_curbopen"); if (ta == null) return; var all = new List<Vector2[]>(); var kind = new List<byte>();
            try
            {
                using (var r = new System.IO.BinaryReader(new System.IO.MemoryStream(ta.bytes)))
                {
                    if (r.ReadUInt32() != 0x4E504F43u || r.ReadInt32() != 1) throw new System.Exception("not a COPN v1 file");
                    for (int n = r.ReadInt32(); n > 0; n--)
                    {
                        var Q = new Vector2[4]; for (int k = 0; k < 4; k++) Q[k] = new Vector2(r.ReadSingle(), r.ReadSingle()) * CityMap.LayoutScale;
                        all.Add(Q);
                    }
                    // behind the patches one byte each: 1 = the photo shows asphalt up to the walk or curb, no concrete apron (a file without them: aprons)
                    while (kind.Count < all.Count && r.BaseStream.Position < r.BaseStream.Length) kind.Add(r.ReadByte());
                }
            }
            catch (System.Exception ex) { Debug.LogWarning("[City] charlotte_curbopen.bytes not used: " + ex.Message); return; }
            for (int k = 0; k < all.Count; k++) { int q = k < kind.Count ? kind[k] : 0; if (q == 2) copnShut.Add(all[k]); else if (q == 4) { if (StreetOpenOn) copnCorner.Add(all[k]); } else if (q == 5) { if (StreetOpenOn) copnWay.Add(all[k]); } else { copnFile.Add(all[k]); copnFileBlack.Add(q == 1 || q == 3); if (q == 3 && StreetOpenOn) copnStreet.Add(all[k]); } }
        }
        static bool CoIn(Vector2[] Q, Vector2 p)
        {
            float s0 = 0f; for (int k = 0; k < 4; k++) { var a = Q[k]; var b = Q[(k + 1) & 3]; float s = (b.x - a.x) * (p.y - a.y) - (b.y - a.y) * (p.x - a.x); if (k == 0) s0 = s; else if (s * s0 < 0f) return false; }
            return s0 != 0f;
        }
        /// <summary>Does the photo show a closed curb at this place?</summary>
        static bool CurbShutAt(Vector2 p) { CurbOpenLoad(); foreach (var Q in copnShut) if (CoIn(Q, p)) return true; return false; }
        /// <summary>The driveways whose mouth stands at a curb the photo shows closed, out of the list.</summary>
        internal static void CurbShutDrives(List<CityHouses.Driveway> into) { CurbOpenLoad(); if (copnShut.Count > 0) into.RemoveAll(d => CurbShutAt(d.foot)); }
        /// <summary>The same for an entrance of a parking lot (where it meets the street's curb).</summary>
        static bool CurbShutEntrance(CityMap map, int i)
        {
            CurbOpenLoad(); if (copnShut.Count == 0 || map.lotEntrances == null || i >= map.lotEntrances.Length) return false;
            var en = map.lotEntrances[i]; var e = map.edges[en.edge]; float s = Mathf.Clamp(en.s, 0f, e.length); var c = e.PointAt(s); if (!CurbShutNear(c)) return false;
            if (ShutWaysOn) { LotEntFrame(e, en.s, en.side, out var mouth, out var n, out _); if (CurbShutMouth(mouth, n)) return true; }   // the same question as for the way behind it (LotEntCorridor): no apron stays behind where the way is left out
            LineModel.Extents(e, s, out float eM, out float eP); return CurbShutAt(c + LineModel.SectionLeft(e, s) * (en.side * (en.side > 0 ? eP : eM)));
        }
        static bool CurbShutMouth(Vector2 mouth, Vector2 n) => CurbShutAt(mouth) || CurbShutAt(mouth + n * 1.5f) || CurbShutAt(mouth + n * 3f);
        static bool CurbShutNear(Vector2 c) { foreach (var Q in copnShut) if ((Q[0] - c).sqrMagnitude < 2500f) return true; return false; }

        static void CurbOpenInstall(CityMap map)
        {
            EnsureLots(map); if (copnIn == apronsByTile) return; copnIn = apronsByTile; CurbOpenings = 0; copnQuads.Clear(); copnBlack.Clear();
            CurbOpenLoad(); var add = copnFile; for (int k = 0; k < add.Count; k++) if (copnFileBlack[k]) copnBlack.Add(add[k]);
            if (copnShut.Count > 0)   // a lot's own mouth in a closed patch (KrLotMouths)
            {
                for (int i = 0; i < apronQuads.Length; i++) { var Q = apronQuads[i]; if (Q != null && Q[0] != Q[1] && CurbShutNear(Q[0]) && (CurbShutAt(0.5f * (Q[0] + Q[1])) || CurbShutAt(0.25f * (Q[0] + Q[1] + Q[2] + Q[3])))) apronQuads[i] = new[] { Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero }; }
                // out of the tiles' lists too: a patch of four zeros contains every point (ApronAt), and all curbs of its tile went down to the street
                foreach (var l in apronsByTile.Values) l.RemoveAll(i => apronQuads[i][0] == apronQuads[i][1]);
            }
            CurbOpenings = add.Count; if (add.Count == 0) return; copnQuads.AddRange(add);
            int at = apronQuads.Length; System.Array.Resize(ref apronQuads, at + add.Count);
            for (int i = 0; i < add.Count; i++)
            {
                var Q = apronQuads[at + i] = add[i]; Vector2 lo = Q[0], hi = Q[0]; foreach (var p in Q) { lo = Vector2.Min(lo, p); hi = Vector2.Max(hi, p); }
                for (int tx = Mathf.FloorToInt(lo.x / TileSize); tx <= Mathf.FloorToInt(hi.x / TileSize); tx++)
                    for (int tz = Mathf.FloorToInt(lo.y / TileSize); tz <= Mathf.FloorToInt(hi.y / TileSize); tz++)
                    { long k = LotTileKey(tx, tz); if (!apronsByTile.TryGetValue(k, out var l)) apronsByTile[k] = l = new List<int>(4); l.Add(at + i); }
            }
            Debug.Log($"[City] curb openings from the photos: {CurbOpenings} patches, {copnShut.Count} places where the curb is closed, {CurbShutWays} ways to lots left out there");
        }
        /// <summary>A surveyed car park keeps off a street by its walk and a strip of grass (SurveyRoadStrips). Not in an opening: there it runs up to the walk.
        /// Cut out of each strip: the openings' patches (convex, so what is left is convex pieces).</summary>
        static void CurbOpenStrips()
        {
            if (copnQuads.Count == 0 || tileStrips.Count == 0) return;
            for (int i = tileStrips.Count - 1; i >= 0; i--)
            {
                var bd = tileStrips[i]; List<Vector2[]> left = null;
                foreach (var Q in copnQuads)
                {
                    if (Mathf.Min(Mathf.Min(Q[0].x, Q[1].x), Mathf.Min(Q[2].x, Q[3].x)) > bd.x1 || Mathf.Max(Mathf.Max(Q[0].x, Q[1].x), Mathf.Max(Q[2].x, Q[3].x)) < bd.x0 ||
                        Mathf.Min(Mathf.Min(Q[0].y, Q[1].y), Mathf.Min(Q[2].y, Q[3].y)) > bd.z1 || Mathf.Max(Mathf.Max(Q[0].y, Q[1].y), Mathf.Max(Q[2].y, Q[3].y)) < bd.z0) continue;
                    if (left == null) left = new List<Vector2[]> { bd.poly };
                    var next = new List<Vector2[]>(); float turn = CoArea2(Q) >= 0f ? 1f : -1f;
                    foreach (var p in left)
                    {
                        var rest = p;
                        for (int k = 0; k < 4 && rest != null; k++)
                        {
                            var o = CoHalf(rest, Q[k], Q[(k + 1) & 3], -turn); if (o != null) next.Add(o);
                            rest = CoHalf(rest, Q[k], Q[(k + 1) & 3], turn);
                        }
                    }
                    left = next;
                }
                if (left == null) continue;
                tileStrips.RemoveAt(i);
                foreach (var p in left)
                {
                    var n = new LotBand { poly = p, x0 = float.MaxValue, z0 = float.MaxValue, x1 = float.MinValue, z1 = float.MinValue };
                    foreach (var v in p) { n.x0 = Mathf.Min(n.x0, v.x); n.z0 = Mathf.Min(n.z0, v.y); n.x1 = Mathf.Max(n.x1, v.x); n.z1 = Mathf.Max(n.z1, v.y); }
                    tileStrips.Add(n);
                }
            }
        }
        /// <summary>Behind an opening whose lot the map lacks the grass began at the walk: the opening's patch is paved to its depth (asphalt, as a shop's yard).
        /// Walks, aprons and lots keep their places over it.</summary>
        static void CurbOpenYards()
        {
            foreach (var Q in copnQuads) { Vector2 a = 0.5f * (Q[0] + Q[3]), b = 0.5f * (Q[1] + Q[2]); G2Add(a, b, 0.5f * Vector2.Distance(Q[0], Q[3]), 0f, 0f, 3); }
        }
        /// <summary>Where the photo shows asphalt up to the walk, the concrete the walk's builder laid behind its cut goes over to the lots' asphalt, same places.</summary>
        static void CurbOpenAsphalt(TileMeshes tm)
        {
            if (copnBlack.Count == 0) return; var pv = buckets[(int)Slot.Pavement]; Vector3 o = tm.origin; if (pv.t.Count == 0) { if (copnStreet.Count > 0) CurbOpenStreets(o); return; } Bucket ab = null; int w = 0;
            for (int k = 0; k + 2 < pv.t.Count; k += 3)
            {
                Vector3 a = pv.v[pv.t[k]], b = pv.v[pv.t[k + 1]], c = pv.v[pv.t[k + 2]]; var m = new Vector2((a.x + b.x + c.x) / 3f + o.x, (a.z + b.z + c.z) / 3f + o.z); bool black = false;
                foreach (var Q in copnBlack)
                {
                    // 1.5 m past its sides too: the pad's last triangles reach out of the patch, and what stayed concrete there stood as teeth on the asphalt
                    float turn = CoArea2(Q) >= 0f ? 1f : -1f; bool inside = true;
                    for (int q = 0; q < 4 && inside; q++) { var u = Q[q]; var v = Q[(q + 1) & 3]; if (turn * ((v.x - u.x) * (m.y - u.y) - (v.y - u.y) * (m.x - u.x)) < -1.5f * (v - u).magnitude) inside = false; }
                    if (inside) { black = true; break; }
                }
                if (!black) { pv.t[w] = pv.t[k]; pv.t[w + 1] = pv.t[k + 1]; pv.t[w + 2] = pv.t[k + 2]; w += 3; continue; }
                if (ab == null) ab = buckets[(int)SlotOf(JunctionProfile, Surface.AsphaltOld)]; int at = ab.v.Count;
                foreach (var p in new[] { a, b, c }) { ab.v.Add(p); ab.uv.Add(new Vector2((p.x + o.x) / 12f, (p.z + o.z) / 12f)); }
                ab.t.Add(at); ab.t.Add(at + 1); ab.t.Add(at + 2);
            }
            if (w < pv.t.Count) pv.t.RemoveRange(w, pv.t.Count - w);
            if (copnStreet.Count > 0) CurbOpenStreets(o);
        }
        static bool CurbStreetNear(Vector3 pA, Vector3 pB) { var m = new Vector2(0.5f * (pA.x + pB.x) + tileOrigin.x, 0.5f * (pA.z + pB.z) + tileOrigin.z); foreach (var Q in copnStreet) if ((Q[0] - m).sqrMagnitude < 3600f) return true; return false; }
        static bool CurbStreetAt(Vector3 p) { var q = new Vector2(p.x + tileOrigin.x, p.z + tileOrigin.z); foreach (var Q in copnStreet) if (CoIn(Q, q)) return true; return false; }
        /// <summary>The gutter's plate runs to a street's mouth (kind 3) and on behind it, not across: the part of a stretch outside the mouths, to a hand's breadth.</summary>
        static void CurbStreetPan(Vector3 pA, Vector3 pB, Vector2 oA, Vector2 oB, bool corner = false)
        {
            int n = Mathf.Max(1, Mathf.CeilToInt(Vector3.Distance(pA, pB) / 0.1f)), from = -1;
            for (int i = 0; i <= n; i++)
            {
                bool free = i < n; if (free) { var c = Vector3.Lerp(pA, pB, (i + 0.5f) / n); var q = new Vector2(c.x + tileOrigin.x, c.z + tileOrigin.z); foreach (var Q in copnStreet) if (CoIn(Q, q)) { free = false; break; } }
                if (free && from < 0) from = i;
                if (free || from < 0) continue;
                float f0 = from / (float)n, f1 = i / (float)n; from = -1;
                PanAdd(Vector3.Lerp(pA, pB, f0), Vector3.Lerp(pA, pB, f1), Vector2.Lerp(oA, oB, f0).normalized, Vector2.Lerp(oA, oB, f1).normalized, corner, !corner && f0 == 0f ? panCa : false, !corner && f1 == 1f ? panCb : false);
            }
        }
        /// <summary>In a street's mouth (kind 3) the lip and the sidewalk's concrete across it go over to asphalt too, same places.</summary>
        static void CurbOpenStreets(Vector3 o)
        {
            var sw = buckets[(int)Slot.Sidewalk]; Bucket ab = null; int w = 0;
            for (int k = 0; k + 2 < sw.t.Count; k += 3)
            {
                Vector3 a = sw.v[sw.t[k]], b = sw.v[sw.t[k + 1]], c = sw.v[sw.t[k + 2]]; var m = new Vector2((a.x + b.x + c.x) / 3f + o.x, (a.z + b.z + c.z) / 3f + o.z); bool street = false;
                foreach (var Q in copnStreet) if (CoIn(Q, m)) { street = true; break; }
                if (!street) { sw.t[w] = sw.t[k]; sw.t[w + 1] = sw.t[k + 1]; sw.t[w + 2] = sw.t[k + 2]; w += 3; continue; }
                if (ab == null) ab = buckets[(int)SlotOf(JunctionProfile, Surface.AsphaltOld)]; int at = ab.v.Count;
                foreach (var p in new[] { a, b, c }) { ab.v.Add(p); ab.uv.Add(new Vector2((p.x + o.x) / 12f, (p.z + o.z) / 12f)); }
                ab.t.Add(at); ab.t.Add(at + 1); ab.t.Add(at + 2);
            }
            if (w < sw.t.Count) sw.t.RemoveRange(w, sw.t.Count - w);
        }
        static float CoArea2(Vector2[] p) { float a = 0f; for (int k = 0; k < p.Length; k++) { var u = p[k]; var w = p[(k + 1) % p.Length]; a += u.x * w.y - w.x * u.y; } return a; }
        /// <summary>The part of a polygon on one side of the line a-b (side +1: left of it); null: nothing worth keeping.</summary>
        static Vector2[] CoHalf(Vector2[] p, Vector2 a, Vector2 b, float side)
        {
            var o = new List<Vector2>(p.Length + 1); var d = b - a; if (d.sqrMagnitude < 1e-8f) return side > 0f ? p : null;
            float S(Vector2 v) => side * (d.x * (v.y - a.y) - d.y * (v.x - a.x));
            for (int k = 0; k < p.Length; k++) { var u = p[k]; var w = p[(k + 1) % p.Length]; float su = S(u), sw = S(w); if (su >= 0f) o.Add(u); if ((su >= 0f) != (sw >= 0f)) o.Add(Vector2.Lerp(u, w, su / (su - sw))); }
            if (o.Count < 3) return null; var r = o.ToArray(); return Mathf.Abs(CoArea2(r)) < 0.01f ? null : r;
        }
    }
}
