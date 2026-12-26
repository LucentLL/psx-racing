using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    public static partial class CityMeshes
    {
        // =====================================================================
        //  THE PHOTO'S VOTES ON UPTOWN'S GROUND (GROUND-144, 12-25). Within 1.1 km of the Square the 7 m behind every walk are paved
        //  (KEEPPAVING), because the survey's silence there is a plaza as often as a lawn: so a cemetery, a park and a churchyard got a
        //  strip of concrete along their streets. Resources/charlotte_groundvotes.bytes (tools/city/ground_votes.py) says for whole
        //  pieces of that silent ground what the State's overhead photo shows: planted or paved, 400 square metres at the least, three to
        //  one. It only votes on WHAT a stretch behind the walk is; the stretch is cut straight across the street, at the street's own
        //  stations, never along the photo's cells. PSX_CITY_GROUNDVOTES=0, or no file: as before.
        // =====================================================================
        public static bool GroundVotesOn = System.Environment.GetEnvironmentVariable("PSX_CITY_GROUNDVOTES") != "0";
        public const string GroundVotesRes = "charlotte_groundvotes";
        static bool gvTried; static byte[] gvCls; static float gvX, gvZ, gvCell; static int gvW, gvH;

        static bool GvLoad()
        {
            if (gvTried) return gvCls != null; gvTried = true; var ta = Resources.Load<TextAsset>(GroundVotesRes); if (ta == null) return false;
            try
            {
                using (var r = new System.IO.BinaryReader(new System.IO.MemoryStream(ta.bytes)))
                {
                    if (new string(r.ReadChars(4)) != "PGVT" || r.ReadInt32() != 1) throw new System.Exception("not PGVT v1");
                    gvX = r.ReadSingle(); gvZ = r.ReadSingle(); gvCell = r.ReadSingle(); gvW = r.ReadInt32(); gvH = r.ReadInt32();
                    var c = new byte[gvW * gvH]; for (int i = 0; i < c.Length;) { byte k = r.ReadByte(); int n = r.ReadUInt16(); while (n-- > 0) c[i++] = k; }
                    gvCls = c; Debug.Log($"[Ground] the photo's votes loaded: {gvW} x {gvH} cells of {gvCell} m");
                }
            }
            catch (System.Exception ex) { Debug.LogWarning("[Ground] " + GroundVotesRes + ".bytes not used: " + ex.Message); gvCls = null; }
            return gvCls != null;
        }

        /// <summary>0 no vote, 1 planted, 2 paved.</summary>
        static int GvAt(Vector2 p)
        {
            int i = Mathf.FloorToInt((p.x - gvX) / gvCell), j = Mathf.FloorToInt((p.y - gvZ) / gvCell);
            return i < 0 || j < 0 || i >= gvW || j >= gvH ? 0 : gvCls[j * gvW + i];
        }

        /// <summary>One station of the band behind a walk (o: the walk's back edge, nn: away from the street, u: along it, st: its length): does most of it lie in a piece the photo calls planted?</summary>
        static bool GvPlanted(Vector2 o, Vector2 nn, Vector2 u, float st, float depth)
        {
            int yes = 0, all = 0;
            for (float t = 1f; t < depth; t += 1f) for (int k = -1; k <= 1; k++) { all++; if (GvAt(o + nn * t + u * (k * st / 3f)) == 1) yes++; }
            return yes * 2 > all;
        }

        /// <summary>A stretch without a vote this short between planted ones, or between one and the street's end, is planted too; a planted stretch shorter than the second is none.</summary>
        const float GvFillM = 20f, GvMinM = 12f;
        static CityMap gvFor; static readonly Dictionary<int, bool[][]> gvSides = new Dictionary<int, bool[][]>();

        /// <summary>Per piece of the street's line, per 3 m of it (the stations of <see cref="G3GrassOf"/>): is the band behind this side's walk planted? Whole stretches: neither
        /// a scrap of concrete left in a park nor a square of lawn before a shop. Over the whole street, so every tile gets the same answer. Null: no votes.</summary>
        static bool[][] GvSide(CityMap map, int ei, int side)
        {
            if (!GroundVotesOn || !GvLoad()) return null; if (gvFor != map) { gvFor = map; gvSides.Clear(); }
            int key = ei * 2 + (side > 0 ? 1 : 0); if (gvSides.TryGetValue(key, out var R)) return R;
            var e = map.edges[ei]; int m = e.pts.Length - 1; R = new bool[m][]; var at = new List<(int seg, int i, float st, bool yes, bool wall)>(); bool any = false;
            for (int seg = 0; seg < m; seg++)
            {
                Vector2 a = e.pts[seg], b = e.pts[seg + 1], d = b - a; float len = d.magnitude; if (len < 0.5f) { R[seg] = System.Array.Empty<bool>(); continue; }
                var u = d / len; var nn = new Vector2(-u.y, u.x) * side; int n = Mathf.Max(1, Mathf.CeilToInt(len / 3f)); float st = len / n; R[seg] = new bool[n];
                float ext = e.plan == null ? e.width * 0.5f : side > 0 ? 0.5f * (e.plan.P(e.s[seg]) + e.plan.P(e.s[seg + 1])) : 0.5f * (e.plan.M(e.s[seg]) + e.plan.M(e.s[seg + 1]));
                for (int i = 0; i < n; i++)
                {
                    var o = a + u * ((i + 0.5f) * st) + nn * (ext + WalkW); bool yes = GvPlanted(o, nn, u, st, G2FrontageUptownM); any |= yes;
                    at.Add((seg, i, st, yes, !yes && (G3Footprint(map, o, 0f) || G2RayToFootprint(map, -1, Mathf.FloorToInt(o.x / TileSize), Mathf.FloorToInt(o.y / TileSize), o, nn, G2FrontageUptownM) < G2FrontageUptownM)));
                }
            }
            if (!any) return gvSides[key] = R;
            for (int pass = 0; pass < 2; pass++)
                for (int i = 0; i < at.Count;)
                {
                    int j = i; float run = 0f; bool wall = false; while (j < at.Count && at[j].yes == at[i].yes) { run += at[j].st; wall |= at[j].wall; j++; }
                    bool whole = i == 0 && j == at.Count, turn = pass == 0 ? !at[i].yes && !whole && !wall && run < GvFillM : at[i].yes && !whole && run < GvMinM;
                    if (turn) for (int k = i; k < j; k++) { var q = at[k]; q.yes = pass == 0; at[k] = q; }
                    i = j;
                }
            foreach (var q in at) R[q.seg][q.i] = q.yes; return gvSides[key] = R;
        }

        /// <summary>One station of concrete left between two lawns of this side is lawn too, unless the survey draws something paved there (a front walk, a slab).</summary>
        static void GvThin(CityMap map, CityMap.Edge e, int side, bool[][] R)
        {
            var at = new List<(int seg, int i)>(); for (int seg = 0; seg < R.Length; seg++) for (int i = 0; i < R[seg].Length; i++) at.Add((seg, i));
            bool On(int k) => k >= 0 && k < at.Count && R[at[k].seg][at[k].i];
            for (int k = 1; k + 1 < at.Count; k++)
            {
                if (On(k) || !On(k - 1) || !On(k + 1)) continue; var (seg, i) = at[k];
                Vector2 a = e.pts[seg], b = e.pts[seg + 1], d = b - a; float len = d.magnitude, st = len / R[seg].Length; var u = d / len; var nn = new Vector2(-u.y, u.x) * side;
                float ext = e.plan == null ? e.width * 0.5f : side > 0 ? 0.5f * (e.plan.P(e.s[seg]) + e.plan.P(e.s[seg + 1])) : 0.5f * (e.plan.M(e.s[seg]) + e.plan.M(e.s[seg + 1]));
                var o = a + u * ((i + 0.5f) * st) + nn * (ext + WalkW); bool paved = G3Footprint(map, o, 0f);
                for (float t = 0.5f; t < G2FrontageUptownM && !paved; t += 1f) for (int j = -1; j <= 1 && !paved; j++) { int q = G3SurveyKind(map, o + nn * t + u * (j * st / 3f)); paved = q >= 0 && q != 1; }
                if (!paved) R[seg][i] = true;
            }
        }
    }
}
