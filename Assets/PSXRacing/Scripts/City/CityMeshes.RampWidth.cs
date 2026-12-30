using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    public static partial class CityMeshes
    {
        // ==================================================================
        //  THE FREEWAY RAMPS' OWN WIDTH (GROUND, 2026-12-26)
        //
        //  The lane plan has no row for a ramp, so every ramp got its lanes and 4 ft of shoulder on each side. In the county's survey a
        //  one lane ramp is about 25 ft wide, 4 ft of paved shoulder on either side, and a two lane ramp 39: 10 ft of shoulder on the right, 5 on the left (99 and 35 ramps on the photos).
        //  Resources/charlotte_rampwidth.bytes ("RMPW" v1, tools/city/ramp_width.py): per piece, at any s, the pavement's edge on the left (0)
        //  and on the right (1) of the map line and the place of the lanes' middle (2, left of the line). A traced curb and a junction's
        //  outline hold over it; where it says nothing the ramp keeps today's width, eased. Off unless PSX_CITY_RAMPWIDTH=1.
        //
        //  (12-29) THE FREEWAYS' PLACE: the lane plan has no row for a freeway, so its lanes lie about the map's line, up to 10 ft beside the real
        //  ones. Resources/charlotte_fwyplace.bytes (the same layout) holds the middle of the lanes (2) as the photos' edge lines and the
        //  survey give it, and the pavement's edges (0, 1). The lanes keep their number and width. Off unless PSX_CITY_FREEPLACE=1.
        // ==================================================================
        static readonly bool RampWidthOn = System.Environment.GetEnvironmentVariable("PSX_CITY_RAMPWIDTH") == "1";
        static readonly bool FreePlaceOn = System.Environment.GetEnvironmentVariable("PSX_CITY_FREEPLACE") == "1";
        static readonly bool RwOn = RampWidthOn || FreePlaceOn;
        static Dictionary<int, List<Vector2[]>> rwOf;   // edge * 3 + side: stretches of (s, value)
        static void RwLoad()
        {
            if (rwOf != null) return; rwOf = new Dictionary<int, List<Vector2[]>>();
            if (RampWidthOn) RwRead("charlotte_rampwidth", "ramps with their own width"); if (FreePlaceOn) RwRead("charlotte_fwyplace", "freeway pieces laid on the surveyed place");
        }
        static void RwRead(string file, string what)
        {
            var ta = Resources.Load<TextAsset>(file); if (ta == null) return; var got = new Dictionary<int, List<Vector2[]>>();
            try
            {
                using (var r = new System.IO.BinaryReader(new System.IO.MemoryStream(ta.bytes)))
                {
                    if (r.ReadUInt32() != 0x524D5057u || r.ReadInt32() != 1) throw new System.Exception("not a RMPW v1 file");
                    for (int n = r.ReadInt32(); n > 0; n--)
                    {
                        int k = r.ReadInt32() * 3 + r.ReadByte(); var v = new Vector2[r.ReadUInt16()]; for (int i = 0; i < v.Length; i++) v[i] = new Vector2(r.ReadSingle(), r.ReadSingle());
                        if (v.Length < 2) continue; if (!got.TryGetValue(k, out var l)) got[k] = l = new List<Vector2[]>(); l.Add(v);
                    }
                }
            }
            catch (System.Exception ex) { Debug.LogWarning("[City] " + file + ".bytes not used: " + ex.Message); return; }
            var ps = new HashSet<int>(); foreach (var kv in got) if (!rwOf.ContainsKey(kv.Key)) { rwOf[kv.Key] = kv.Value; ps.Add(kv.Key / 3); }
            Debug.Log($"[City] {what}: {ps.Count}");
        }
        static bool RwHas(int ei) { if (!RwOn) return false; RwLoad(); return rwOf.ContainsKey(ei * 3) || rwOf.ContainsKey(ei * 3 + 1) || rwOf.ContainsKey(ei * 3 + 2); }

        /// <summary>A freeway that was only laid beside the map's line keeps its own shoulder, rumble strip and all (it lost it on every shifted piece: a road with a plan draws plain asphalt outside its edge line).</summary>
        static bool RwOwnShoulder(CityMap.Edge e) { if (!FreePlaceOn || slN == null || slN[e.index] >= 0) return false; RwLoad(); int k = e.index * 3; return rwOf.ContainsKey(k + 2) && !rwOf.ContainsKey(k) && !rwOf.ContainsKey(k + 1); }

        /// <summary>Is the verge between s0 and s1 plain, or held by a retaining wall and nothing else? Behind such a wall the ground lies at its top: a mast stands there (the wall grew longer beside a ramp with its real width).</summary>
        static bool RwBehindWall(int side, float s0, float s1)
        {
            bool wall = false;
            for (int i = 1; i < sections.Count; i++)
            {
                var A = sections[i - 1]; var B = sections[i]; if (B.s <= s0) continue; if (A.s >= s1) break; var f = spanFlags[i]; var sf = f[side];
                if (f.skip || f.elev || f.wedge || f.approach || !f.decided || sf.gap || sf.rail && !sf.retain || sf.cut || sf.median || sf.union || A.collapsed || B.collapsed || A.Strip(side) >= 0f || B.Strip(side) >= 0f || SpanOnWBeam(side, i)) return false; wall |= sf.retain;
            }
            return wall;
        }

        /// <summary>Does a ramp with its own width leave or join this road, itself or through one short ramp?</summary>
        static bool RwBeside(CityMap map, CityMap.Edge e)
        {
            if (!RwOn) return false; if (RwHas(e.index)) return true;
            foreach (int n in new[] { e.a, e.b }) foreach (int k in map.nodeEdges[n])
            {
                if (k == e.index) continue; if (RwHas(k)) return true; var r = map.edges[k]; if (!r.link) continue;   // (and through one short ramp to the next)
                foreach (int k2 in map.nodeEdges[r.a == n ? r.b : r.a]) if (k2 != k && RwHas(k2)) return true;
            }
            return false;
        }

        /// <summary>The survey's value of a ramp at arc s: which = 0 its left edge, 1 its right edge, 2 the middle of its lanes. t stays as it is where the file says nothing.</summary>
        static bool RwAt(int ei, float s, int which, ref float t)
        {
            if (!RwOn) return false; RwLoad(); if (!rwOf.TryGetValue(ei * 3 + which, out var l)) return false;
            foreach (var c in l)
            {
                if (s < c[0].x - 0.01f || s > c[c.Length - 1].x + 0.01f) continue;
                int k = 1; while (k < c.Length - 1 && c[k].x < s) k++;
                t = Mathf.Lerp(c[k - 1].y, c[k].y, Mathf.InverseLerp(c[k - 1].x, c[k].x, s)); return true;
            }
            return false;
        }
    }
}
