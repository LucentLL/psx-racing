using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  CITY PART 1 (BUILDER, 12-30): only the finished places are baked anew, every other tile stays as an earlier bake made it. A new rule
    //  that would change ordinary corners too may therefore act at the finished places only, else a new tile and the old one beside it
    //  would not meet. Resources/charlotte_parts.bytes ("PART" v2: count, then x, z, radius in map meters; count, then the streets), written by the cut-back
    //  program beside the places' data; in a player too, because the heights a car drives on follow the same rules.
    //  No file: the rules act nowhere. PSX_CITY_PARTS=all: everywhere, for the bake of the whole city.
    // ======================================================================
    public static class CityParts
    {
        static readonly bool everywhere = System.Environment.GetEnvironmentVariable("PSX_CITY_PARTS") == "all";
        public static bool Everywhere => everywhere;
        const float Cell = 256f; static Dictionary<long, List<Vector3>> at; static bool tried; public static int Count; static readonly HashSet<int> streets = new HashSet<int>();
        static long Key(int x, int z) => ((long)x << 32) ^ (uint)z;

        /// <summary>Once, on the main thread, before the street file is read (CityMap): the city's workers ask too.</summary>
        public static void Load()
        {
            if (tried) return; tried = true; var ta = Resources.Load<TextAsset>("charlotte_parts"); if (ta == null) return; var by = ta.bytes; Resources.UnloadAsset(ta);
            using (var r = new BinaryReader(new MemoryStream(by)))
            {
                if (new string(r.ReadChars(4)) != "PART" || r.ReadInt32() != 2) { Debug.LogError("[CityParts] charlotte_parts.bytes is not PART v2"); return; }
                at = new Dictionary<long, List<Vector3>>(); Count = r.ReadInt32();
                for (int i = 0; i < Count; i++)
                {
                    var c = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()) * CityMap.LayoutScale;
                    for (int x = Mathf.FloorToInt((c.x - c.z) / Cell); x <= Mathf.FloorToInt((c.x + c.z) / Cell); x++)
                        for (int z = Mathf.FloorToInt((c.y - c.z) / Cell); z <= Mathf.FloorToInt((c.y + c.z) / Cell); z++)
                        { long k = Key(x, z); if (!at.TryGetValue(k, out var l)) at[k] = l = new List<Vector3>(); l.Add(c); }
                }
                for (int n = r.ReadInt32(); n > 0; n--) streets.Add(r.ReadInt32());
                Debug.Log($"[CityParts] the finished places' own rules act in {Count} circles and on {streets.Count} streets");
            }
        }

        /// <summary>Is this one of the finished places' streets?</summary>
        public static bool Street(int edge) { if (everywhere) return true; if (!tried) Load(); return streets.Contains(edge); }

        /// <summary>Does a finished place reach into the tile whose corner this is? (For a rule that works on a whole tile, as the thinning does.)</summary>
        public static bool Tile(Vector3 corner)
        {
            if (everywhere) return true; if (!tried) Load(); if (at == null) return false; float x = corner.x, z = corner.z;
            if (!at.TryGetValue(Key(Mathf.RoundToInt(x / Cell), Mathf.RoundToInt(z / Cell)), out var l)) return false;
            foreach (var c in l) { float dx = c.x - Mathf.Clamp(c.x, x, x + Cell), dz = c.y - Mathf.Clamp(c.y, z, z + Cell); if (dx * dx + dz * dz <= c.z * c.z) return true; }
            return false;
        }

        /// <summary>Does this spot (city meters) belong to a finished place?</summary>
        public static bool Here(Vector2 p)
        {
            if (everywhere) return true; if (!tried) Load(); if (at == null) return false;
            if (!at.TryGetValue(Key(Mathf.FloorToInt(p.x / Cell), Mathf.FloorToInt(p.y / Cell)), out var l)) return false;
            foreach (var c in l) if ((p.x - c.x) * (p.x - c.x) + (p.y - c.y) * (p.y - c.y) <= c.z * c.z) return true;
            return false;
        }
    }

    /// <summary>CITY PART 1, the heights (12-30). The solve carries a change of one street on along every street that hangs on it. So the streets beside a finished place keep the heights the
    /// shipped city has, and the place's own streets run out to them, in one long rounded curve, before the next crossing or bridge. Which streets, and the finished heights, are worked out by
    /// tools/city/part/heights.py and stand in Resources/charlotte_keepheights.bytes ("KHGT"). No file: nothing. PSX_DUMP_HEIGHTS=file: writes all heights as solved, with the survey's beside them.</summary>
    public static partial class CityElevation
    {
        static void PartHold(CityMap map)
        {
            var dump = System.Environment.GetEnvironmentVariable("PSX_DUMP_HEIGHTS"); if (!string.IsNullOrEmpty(dump) && !File.Exists(dump)) PartDump(map, dump);
            if (CityParts.Everywhere) return; var ta = Resources.Load<TextAsset>("charlotte_keepheights"); if (ta == null) return; var by = ta.bytes; Resources.UnloadAsset(ta); int held = 0, odd = 0, joints = 0;
            using (var r = new BinaryReader(new MemoryStream(by)))
            {
                if (new string(r.ReadChars(4)) != "KHGT" || r.ReadInt32() != 2) { Debug.LogError("[CityParts] charlotte_keepheights.bytes is not KHGT v2"); return; }
                for (int k = r.ReadInt32(); k > 0; k--)
                {
                    int ei = r.ReadInt32(), n = r.ReadInt32(); int fl = r.ReadByte(); var S = new float[n]; var Y = new float[n]; var G = new float[n]; var E = new bool[n]; var T = new bool[n];
                    for (int i = 0; i < n; i++) { S[i] = r.ReadSingle(); Y[i] = r.ReadSingle(); G[i] = r.ReadSingle(); int q = r.ReadByte(); E[i] = (q & 1) != 0; T[i] = (q & 2) != 0; }
                    if (ei >= map.edges.Length || n < 2 || Mathf.Abs(map.edges[ei].length - S[n - 1]) > 0.02f) { odd++; continue; }
                    var e = map.edges[ei]; e.stS = S; e.stY = Y; e.stElev = E; if ((fl & 1) != 0) e.stSag = G; if ((fl & 2) != 0) e.stSeat = T; held++;
                }
                for (int k = r.ReadInt32(); k > 0; k--) { int n = r.ReadInt32(); float y = r.ReadSingle(), ys = r.ReadSingle(); if (n >= map.nodes.Length) { odd++; continue; } map.nodeY[n] = y; if (nodeYSolved != null && n < nodeYSolved.Length) nodeYSolved[n] = ys; joints++; }
            }
            if (odd > 0) Debug.LogError($"[CityParts] charlotte_keepheights.bytes was made for other streets: {odd} of its rows do not fit");
            Debug.Log($"[CityParts] {held} streets and {joints} joints at and beside the finished places have the kept heights");
        }

        static void PartDump(CityMap map, string file)
        {
            using (var w = new BinaryWriter(File.Create(file)))
            {
                w.Write(new[] { 'D', 'H', 'G', 'T' }); w.Write(2); w.Write(map.edges.Length);
                foreach (var e in map.edges)
                {
                    int n = e.stY == null ? 0 : e.stY.Length; w.Write(n); w.Write((byte)((e.stSag != null ? 1 : 0) | (e.stSeat != null ? 2 : 0)));
                    for (int i = 0; i < n; i++)
                    {
                        w.Write(e.stS[i]); w.Write(e.stY[i]); w.Write(e.stSag != null ? e.stSag[i] : 0f); w.Write((byte)((e.stElev != null && e.stElev[i] ? 1 : 0) | (e.stSeat != null && e.stSeat[i] ? 2 : 0)));
                        var p = e.PointAt(e.stS[i]); w.Write(MeasuredAt(e, e.stS[i])); w.Write(BaseY(p.x, p.y));
                    }
                }
                w.Write(map.nodes.Length); for (int n = 0; n < map.nodes.Length; n++) { w.Write(map.nodeY[n]); w.Write(nodeYSolved != null && n < nodeYSolved.Length ? nodeYSolved[n] : map.nodeY[n]); }
            }
        }
        static float MeasuredAt(CityMap.Edge e, float s)
        {
            if (e.mY == null || e.mY.Length < 2) return float.NaN; float f = Mathf.Clamp01(s / Mathf.Max(0.01f, e.length)) * (e.mY.Length - 1); int k = Mathf.Clamp(Mathf.FloorToInt(f), 0, e.mY.Length - 2); return Mathf.LerpUnclamped(e.mY[k], e.mY[k + 1], f - k);
        }
    }
}
