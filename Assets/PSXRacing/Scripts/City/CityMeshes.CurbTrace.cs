using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    public static partial class CityMeshes
    {
        // ==================================================================
        //  CURBS TRACED BY HAND ON THE OVERHEAD PHOTO (2026-12-26)
        //
        //  At the places whose paint was traced (PSX_CITY_PAINTPLAN) both curbs of every street were traced along the whole length as
        //  well: the lane plan holds one value every ten meters, so a parking bay's end was smeared over thirty feet, and it may not
        //  put the curb inside the game's own lanes, which are wider than the painted ones. Resources/charlotte_curbtrace.bytes
        //  ("CTRC" v1): per piece of street and side the distance from the map line at any s. No file or paint plan off: nothing changes.
        // ==================================================================
        static Dictionary<int, List<Vector2[]>> ctOf;   // edge * 2 + (left 0, right 1): stretches of (s, distance)
        static void CtLoad()
        {
            if (ctOf != null) return; ctOf = new Dictionary<int, List<Vector2[]>>();
            var ta = Resources.Load<TextAsset>("charlotte_curbtrace"); if (ta == null) return; var got = new Dictionary<int, List<Vector2[]>>();
            try
            {
                using (var r = new System.IO.BinaryReader(new System.IO.MemoryStream(ta.bytes)))
                {
                    if (r.ReadUInt32() != 0x43525443u || r.ReadInt32() != 1) throw new System.Exception("not a CTRC v1 file");
                    for (int n = r.ReadInt32(); n > 0; n--)
                    {
                        int k = r.ReadInt32() * 2 + r.ReadByte(); var v = new Vector2[r.ReadUInt16()]; for (int i = 0; i < v.Length; i++) v[i] = new Vector2(r.ReadSingle(), r.ReadSingle());
                        if (v.Length < 2) continue; if (!got.TryGetValue(k, out var l)) got[k] = l = new List<Vector2[]>(); l.Add(v);
                    }
                }
            }
            catch (System.Exception ex) { Debug.LogWarning("[City] charlotte_curbtrace.bytes not used: " + ex.Message); return; }
            ctOf = got; Debug.Log($"[City] traced curbs: {ctOf.Count} sides of streets");
        }
        /// <summary>(GROUND 145) Is either curb of this street piece traced? A ramp or a bridge has no row in the lane plan; its traced curbs count all the same.</summary>
        static bool CtHas(int ei) { if (!PaintPlanOn) return false; CtLoad(); return ctOf.ContainsKey(ei * 2) || ctOf.ContainsKey(ei * 2 + 1); }
        const float CtRun = 8f;   // past the end of a traced stretch the plan's own curb comes back over this many meters

        /// <summary>0 where the curb of this side is traced, 1 from 8 m past the traced stretch: an exit or turn lane may not push the road out over a curb read from the photo
        /// (University City Boulevard at W.T. Harris: the exit lane put it 2.5 to 4 ft too far out).</summary>
        internal static float CtFree(int ei, float s, bool plus) => OlFree(ei, s, plus) * CtFree0(ei, s, plus);
        static float CtFree0(int ei, float s, bool plus)
        {
            if (!PaintPlanOn || ctOf == null || !ctOf.TryGetValue(ei * 2 + (plus ? 0 : 1), out var l)) return 1f;
            float best = CtRun; foreach (var c in l) best = Mathf.Min(best, Mathf.Max(0f, Mathf.Max(c[0].x - s, s - c[c.Length - 1].x))); return best <= 0.6f ? 0f : best / CtRun;
        }

        /// <summary>The traced curb at arc s of a street piece, on its left (plus) or right side. t holds the plan's own value (NaN: none). False: not traced here.</summary>
        static bool CtCurbAt(int ei, float s, bool plus, ref float t)
        {
            if (!PaintPlanOn) return false; CtLoad(); if (!ctOf.TryGetValue(ei * 2 + (plus ? 0 : 1), out var l)) return false;
            float best = CtRun, v = 0f;
            foreach (var c in l)
            {
                float a = c[0].x, b = c[c.Length - 1].x, off = Mathf.Max(a - s, s - b); if (off >= best) continue;
                best = Mathf.Max(0f, off); if (off > 0f) { v = s < a ? c[0].y : c[c.Length - 1].y; continue; }
                int k = 1; while (k < c.Length - 1 && c[k].x < s) k++;
                v = Mathf.Lerp(c[k - 1].y, c[k].y, Mathf.InverseLerp(c[k - 1].x, c[k].x, s)); break;
            }
            if (best >= CtRun || best > 0.6f && float.IsNaN(t)) return false;
            t = best <= 0.6f ? v : Mathf.Lerp(v, t, best / CtRun); return true;
        }
    }
}
