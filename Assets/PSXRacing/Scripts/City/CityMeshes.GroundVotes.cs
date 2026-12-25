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
            if (!GroundVotesOn || !GvLoad()) return false; int yes = 0, all = 0;
            for (float t = 1f; t < depth; t += 1f) for (int k = -1; k <= 1; k++) { all++; if (GvAt(o + nn * t + u * (k * st / 3f)) == 1) yes++; }
            return yes * 2 > all;
        }
    }
}
