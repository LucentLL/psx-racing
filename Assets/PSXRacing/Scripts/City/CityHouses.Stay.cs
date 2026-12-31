using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// THE HOUSES STAY (MEDIANS, 2026-12-30; PSX_CITY_HOUSESTAY, off unless "1"). Every made-up house stands where its street's number and the
    /// distance along it say (CityBuildings.Precompute), or in a block within 250 m of any street (FillInto). A side street added to a lap, or a
    /// street cut in two for it, therefore moved, turned or invented houses up to 250 m away, and their level lots left steps of up to 2 m in the
    /// grass where a new tile met one of today's (University City, 24 tiles). With the switch the listed tiles keep the houses today's game has:
    /// Resources/charlotte_housestay.bytes, our own generator's rows from today's streets (Editor/HouseStayDump.cs, HouseStayPack.py). A listed
    /// house in the way of a new street is left out. The list exists twice: with the building letters off (BldgKeepGround) and on.
    /// </summary>
    public static partial class CityHouses
    {
        public static bool HouseStayOn = System.Environment.GetEnvironmentVariable("PSX_CITY_HOUSESTAY") == "1";
        public const string StayResName = "charlotte_housestay"; const uint StayMagic = 0x31595448u;   // "HTY1"
        static bool stRead; static HashSet<long> stTiles; static HashSet<int> stNew; static List<CityBuildings.B> stFront; static List<bool> stLeft; static Dictionary<long, List<House>> stFill; public static string StayReport = "";
        /// <summary>Tools: every frontage house Precompute places (and whether it is only a kept place).</summary>
        public static List<(CityBuildings.B b, bool left)> StayLog;

        static void StayLoad()
        {
            if (stRead) return; stRead = true; if (!HouseStayOn) return;
            var ta = Resources.Load<TextAsset>(StayResName); if (ta == null) { Debug.LogError("[City] PSX_CITY_HOUSESTAY=1, but " + StayResName + ".bytes is not in Resources"); return; }
            using (var r = new BinaryReader(new MemoryStream(ta.bytes)))
            {
                if (r.ReadUInt32() != StayMagic) { Debug.LogError("[City] " + StayResName + ".bytes: not this format"); return; }
                stNew = new HashSet<int>(); for (int n = r.ReadInt32(); n > 0; n--) stNew.Add(r.ReadInt32());
                var tl = new HashSet<long>(); for (int n = r.ReadInt32(); n > 0; n--) { int x = r.ReadInt32(), z = r.ReadInt32(); tl.Add(TKey(x, z)); }
                for (int state = 0; state < 2; state++)
                {
                    var fr = new List<CityBuildings.B>(); var lf = new List<bool>(); var fi = new Dictionary<long, List<House>>();
                    for (int n = r.ReadInt32(); n > 0; n--)
                    {
                        var b = new CityBuildings.B { pos = new Vector2(r.ReadSingle(), r.ReadSingle()), yaw = r.ReadSingle(), w = r.ReadSingle(), d = r.ReadSingle(), h = r.ReadSingle(), style = r.ReadByte(), kind = r.ReadByte(), gable = r.ReadByte() != 0 };
                        lf.Add(r.ReadByte() != 0); fr.Add(b);
                    }
                    for (int n = r.ReadInt32(); n > 0; n--)
                    {
                        var h = new House { kind = 4, c = new Vector2(r.ReadSingle(), r.ReadSingle()), u = new Vector2(r.ReadSingle(), r.ReadSingle()), hu = r.ReadSingle(), hv = r.ReadSingle(), eaveH = r.ReadSingle(), riseH = r.ReadSingle(), front = new Vector2(r.ReadSingle(), r.ReadSingle()) };
                        long k = TKey(Mathf.FloorToInt((h.c.x - 3f) / TileM), Mathf.FloorToInt((h.c.y - 3f) / TileM)); if (!fi.TryGetValue(k, out var l)) fi[k] = l = new List<House>(); l.Add(h);   // (3 m: a tile's last cell reaches half a metre past its border, its first house stands 7.5 m in)
                    }
                    if ((state == 1) == CityMeshes.SmallBldg3On) { stFront = fr; stLeft = lf; stFill = fi; }
                }
                stTiles = tl; if (r.BaseStream.Position < r.BaseStream.Length) CityPoles.StayRead(r);   // (today's poles)
            }
        }

        /// <summary>Is this one of the tiles whose houses are listed?</summary>
        public static bool StayTile(Vector2 p) { if (!HouseStayOn) return false; StayLoad(); return stTiles != null && stTiles.Contains(TKey(Mathf.FloorToInt(p.x / TileM), Mathf.FloorToInt(p.y / TileM))); }

        /// <summary>A street today's game does not have: no house turns to it.</summary>
        static bool StayNew(int edge) { if (!HouseStayOn) return false; StayLoad(); return stNew != null && stNew.Contains(edge); }

        /// <summary>The nearest street in <paramref name="ei"/> is one today's game does not have: look again without those. False: there is no other.</summary>
        internal static bool StayStreet(CityMap map, Vector2 p, float r, ref int ei, ref float s, ref float dist)
        {
            if (!StayNew(ei)) return true; int b = -1; float bs = 0f, bd = float.MaxValue; segs.Clear(); map.EdgeSegsInRect(p - Vector2.one * r, p + Vector2.one * r, segs);
            foreach (int packed in segs)
            {
                int o = packed >> 12, si = packed & 0xFFF; var e = map.edges[o]; if (e.link || StayNew(o)) continue; Vector2 a = e.pts[si], d = e.pts[si + 1] - a; float L2 = d.sqrMagnitude, t = L2 > 1e-8f ? Mathf.Clamp01(Vector2.Dot(p - a, d) / L2) : 0f, dd = Vector2.Distance(p, a + d * t);
                if (dd < bd) { bd = dd; b = o; bs = e.s[si] + Mathf.Sqrt(L2) * t; }
            }
            ei = b; s = bs; dist = bd; return b >= 0 && bd <= r;
        }

        /// <summary>Tools and the poles: the lists are read.</summary>
        internal static void StayReady() { if (HouseStayOn) StayLoad(); }

        /// <summary>Does a listed house stand in a street of now (its pavement and <paramref name="room"/> m)?</summary>
        static bool StayInWay(CityMap map, Vector2 c, float half, float room)
        {
            segs.Clear(); float r = CityElevation.MaxCorridorHalf + half + room; map.EdgeSegsInRect(c - Vector2.one * r, c + Vector2.one * r, segs);
            foreach (int packed in segs)
            {
                var o = map.edges[packed >> 12]; int si = packed & 0xFFF; Vector2 a = o.pts[si], d = o.pts[si + 1] - a; float L2 = d.sqrMagnitude, t = L2 > 1e-8f ? Mathf.Clamp01(Vector2.Dot(c - a, d) / L2) : 0f;
                if (Vector2.Distance(c, a + d * t) < o.HalfMax + room + half) return true;
            }
            return false;
        }

        /// <summary>Precompute: the listed frontage houses, before the streets place theirs. <paramref name="claim"/> marks a house's cells as taken.</summary>
        internal static void StayFront(CityMap map, System.Action<CityBuildings.B, bool> put)
        {
            if (!HouseStayOn) return; StayLoad(); if (stTiles == null) return; int gone = 0;
            for (int i = 0; i < stFront.Count; i++) { var b = stFront[i]; if (StayInWay(map, b.pos, 0.5f * Mathf.Min(b.w, b.d), 2.5f)) { gone++; continue; } put(b, stLeft[i]); }
            StayReport = $"{stTiles.Count} tiles keep today's houses: {stFront.Count - gone} along streets, {gone} in the way of a street left out"; Debug.Log("[City] HOUSESTAY: " + StayReport);
        }

        /// <summary>FillInto: the listed houses of the blocks; false for a tile that is not listed.</summary>
        static bool StayFill(CityMap map, Tile t)
        {
            if (!HouseStayOn) return false; StayLoad(); long k = TKey(t.tx, t.tz); if (stTiles == null || !stTiles.Contains(k)) return false;
            if (stFill.TryGetValue(k, out var l)) foreach (var h in l) if (!StayInWay(map, h.c, h.hv, 5f)) t.fill.Add(new House { kind = 4, c = h.c, u = h.u, hu = h.hu, hv = h.hv, eaveH = h.eaveH, riseH = h.riseH, front = h.front });
            return true;
        }
    }

    public static partial class CityMeshes
    {
        /// <summary>The street a building shows its front, door or steps to: the nearest that is no ramp, and with PSX_CITY_HOUSESTAY none that today's game does not have.</summary>
        static bool FrontStreet(CityMap map, Vector2 p, float r, out int ei, out float s, out float dist)
        {
            if (!map.NearestRoadPoint(p, r, true, out ei, out s, out dist)) return false;
            return !CityHouses.HouseStayOn || CityHouses.StayStreet(map, p, r, ref ei, ref s, ref dist);
        }
    }
}
