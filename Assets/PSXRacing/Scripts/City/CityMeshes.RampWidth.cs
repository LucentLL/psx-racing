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
        //  one lane ramp is about 28 to 35 ft wide and a two lane ramp 38 to 43: 10 to 12 ft of paved shoulder on the right, 3 to 7 on the left.
        //  Resources/charlotte_rampwidth.bytes ("RMPW" v1, tools/city/ramp_width.py): per piece, at any s, the pavement's edge on the left (0)
        //  and on the right (1) of the map line and the place of the lanes' middle (2, left of the line). A traced curb and a junction's
        //  outline hold over it; where it says nothing the ramp keeps today's width, eased. Off unless PSX_CITY_RAMPWIDTH=1.
        // ==================================================================
        static readonly bool RampWidthOn = System.Environment.GetEnvironmentVariable("PSX_CITY_RAMPWIDTH") == "1";
        static Dictionary<int, List<Vector2[]>> rwOf;   // edge * 3 + side: stretches of (s, value)
        static void RwLoad()
        {
            if (rwOf != null) return; rwOf = new Dictionary<int, List<Vector2[]>>();
            var ta = Resources.Load<TextAsset>("charlotte_rampwidth"); if (ta == null) return; var got = new Dictionary<int, List<Vector2[]>>();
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
            catch (System.Exception ex) { Debug.LogWarning("[City] charlotte_rampwidth.bytes not used: " + ex.Message); return; }
            rwOf = got; int p = 0; foreach (int k in got.Keys) if (k % 3 == 0) p++; Debug.Log($"[City] ramps with their own width: {p}");
        }
        static bool RwHas(int ei) { if (!RampWidthOn) return false; RwLoad(); return rwOf.ContainsKey(ei * 3) || rwOf.ContainsKey(ei * 3 + 1); }

        /// <summary>The survey's value of a ramp at arc s: which = 0 its left edge, 1 its right edge, 2 the middle of its lanes. t stays as it is where the file says nothing.</summary>
        static bool RwAt(int ei, float s, int which, ref float t)
        {
            if (!RampWidthOn) return false; RwLoad(); if (!rwOf.TryGetValue(ei * 3 + which, out var l)) return false;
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
