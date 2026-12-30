using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  CITY PART 1, THE MADE-UP HOUSES (BUILDER, 12-30). The filler sets houses along every street and in the blocks behind it. A finished place adds pieces
    //  of streets and moves others, and about 60 small houses stood in the woods beside Prine Place (University City) that are not there. So at the finished
    //  places the made-up houses are the ones the shipped city has: Resources/charlotte_fillkeep.bytes ("FILL" v1), cut out of a dump of today's filler by
    //  citypart.py. Only a house that one of the places' streets runs through now is left out. Tiles that are not in the file: worked out as always. No file: nothing.
    // ======================================================================
    public static partial class CityHouses
    {
        sealed class PartTile { public List<CityBuildings.B> lots, gone; public List<House> fill; }
        static Dictionary<long, PartTile> partFill; static bool partTried;
        /// <summary>A house this near the pavement of a finished place's street (where its sidewalk lies) is left out.</summary>
        const float PartClearM = 2.5f;

        static void PartLoad()
        {
            if (partTried) return; partTried = true; if (CityParts.Everywhere) return;
            var ta = Resources.Load<TextAsset>("charlotte_fillkeep"); if (ta == null) return; var by = ta.bytes; Resources.UnloadAsset(ta);
            using (var r = new BinaryReader(new MemoryStream(by)))
            {
                if (new string(r.ReadChars(4)) != "FILL" || r.ReadInt32() != 1) { Debug.LogError("[CityParts] charlotte_fillkeep.bytes is not FILL v1"); return; }
                List<CityBuildings.B> Lots()
                {
                    int n = r.ReadInt32(); var l = new List<CityBuildings.B>(n);
                    for (int i = 0; i < n; i++)
                        l.Add(new CityBuildings.B { pos = new Vector2(r.ReadSingle(), r.ReadSingle()), yaw = r.ReadSingle(), w = r.ReadSingle(), d = r.ReadSingle(), h = r.ReadSingle(),
                                                    style = r.ReadByte(), kind = r.ReadByte(), gable = r.ReadByte() != 0, gone = r.ReadByte() != 0, scale = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()) });
                    return l;
                }
                partFill = new Dictionary<long, PartTile>();
                for (int k = r.ReadInt32(); k > 0; k--)
                {
                    int tx = r.ReadInt32(), tz = r.ReadInt32(); var t = new PartTile { lots = Lots(), gone = Lots() }; int n = r.ReadInt32(); t.fill = new List<House>(n);
                    for (int i = 0; i < n; i++)
                        t.fill.Add(new House { kind = 4, c = new Vector2(r.ReadSingle(), r.ReadSingle()), u = new Vector2(r.ReadSingle(), r.ReadSingle()), hu = r.ReadSingle(), hv = r.ReadSingle(),
                                               eaveH = r.ReadSingle(), riseH = r.ReadSingle(), front = new Vector2(r.ReadSingle(), r.ReadSingle()) });
                    partFill[TKey(tx, tz)] = t;
                }
            }
        }

        /// <summary>Does a street of the finished places run through this house, or so close by that its sidewalk would lie in it?</summary>
        static bool PartCrossed(CityMap map, House h)
        {
            float reach = Mathf.Max(h.hu, h.hv) * 1.5f + CityElevation.MaxCorridorHalf + PartClearM; var segs = new HashSet<int>();
            map.EdgeSegsInRect(h.c - Vector2.one * reach, h.c + Vector2.one * reach, segs);
            foreach (var packed in segs)
            {
                int ei = packed >> 12, si = packed & 0xFFF; if (!CityParts.Street(ei)) continue; var e = map.edges[ei]; if (e.tunnel) continue;
                Vector2 a = e.pts[si], d = e.pts[si + 1] - a; int n = Mathf.Max(1, Mathf.CeilToInt(d.magnitude / 1.5f));
                int side = e.SideOf(si, h.c); float at = e.s[si];   // (the edge at this place, not the widest the street is anywhere along itself)
                for (int k = 0; k <= n; k++) if (BoxDist(h, a + d * ((float)k / n)) < e.PaveEdgeM(at + d.magnitude * k / n, side) + PartClearM) return true;
            }
            return false;
        }
        static House PartBox(CityBuildings.B b) => new House { c = b.pos, u = new Vector2(Mathf.Cos(b.yaw), -Mathf.Sin(b.yaw)), hu = b.w * 0.5f, hv = b.d * 0.5f };

        /// <summary>The end of CityBuildings.Precompute: the rows of houses and shops along the streets, in the tiles of the file.</summary>
        public static void PartFront(CityMap map, Dictionary<long, List<CityBuildings.B>> byTile)
        {
            PartLoad(); if (partFill == null) return; int kept = 0, crossed = 0;
            foreach (var kv in partFill)
            {
                var l = new List<CityBuildings.B>(kv.Value.lots.Count);
                foreach (var b in kv.Value.lots) if ((b.kind == 0 || CityProps.IsHome(b.kind)) && PartCrossed(map, PartBox(b))) crossed++; else l.Add(b);
                kept += l.Count; if (l.Count > 0) byTile[kv.Key] = l; else byTile.Remove(kv.Key);
                if (kv.Value.gone.Count > 0) CityBuildings.LeftOut[kv.Key] = new List<CityBuildings.B>(kv.Value.gone); else CityBuildings.LeftOut.Remove(kv.Key);
            }
            Debug.Log($"[CityParts] made-up houses and shops along the streets of {partFill.Count} tiles stand as in the shipped city: {kept}; {crossed} left out, a street runs there now");
        }

        /// <summary>The start of FillInto: the houses in the blocks behind the streets. False: the tile is not in the file.</summary>
        static bool PartInto(CityMap map, Tile t)
        {
            if (partFill == null || !partFill.TryGetValue(TKey(t.tx, t.tz), out var p)) return false;
            foreach (var h in p.fill)
                if (!PartCrossed(map, h)) t.fill.Add(new House { kind = 4, c = h.c, u = h.u, hu = h.hu, hv = h.hv, eaveH = h.eaveH, riseH = h.riseH, front = h.front });
            return true;
        }

        /// <summary>For the editor (PartFillDump): the whole city's made-up houses as they stand with this data, in the file's own form. Returns how many tiles, rows along the streets and houses behind them.</summary>
        public static (int tiles, int lots, int fill) PartDump(CityMap map, CityMeshes.Trims trims, Dictionary<long, List<CityBuildings.B>> byTile, string file)
        {
            Bind(map, trims, byTile); Vector2 lo = Vector2.one * 1e9f, hi = -lo; foreach (var e in map.edges) foreach (var p in e.pts) { lo = Vector2.Min(lo, p); hi = Vector2.Max(hi, p); }
            int nt = 0, nl = 0, nf = 0;
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                void V(Vector2 v) { w.Write(v.x); w.Write(v.y); }
                void Lots(Dictionary<long, List<CityBuildings.B>> from, long key)
                {
                    from.TryGetValue(key, out var l); w.Write(l == null ? 0 : l.Count); if (l == null) return;
                    foreach (var b in l) { V(b.pos); w.Write(b.yaw); w.Write(b.w); w.Write(b.d); w.Write(b.h); w.Write(b.style); w.Write(b.kind); w.Write((byte)(b.gable ? 1 : 0)); w.Write((byte)(b.gone ? 1 : 0)); w.Write(b.scale.x); w.Write(b.scale.y); w.Write(b.scale.z); }
                }
                w.Write(new[] { 'F', 'I', 'L', 'L' }); w.Write(1); w.Write(0);
                for (int tz = Mathf.FloorToInt(lo.y / TileM) - 1; tz <= Mathf.FloorToInt(hi.y / TileM) + 1; tz++)
                    for (int tx = Mathf.FloorToInt(lo.x / TileM) - 1; tx <= Mathf.FloorToInt(hi.x / TileM) + 1; tx++)
                    {
                        long key = TKey(tx, tz); var t = new Tile { tx = tx, tz = tz }; FillInto(map, t); bool a = byTile.TryGetValue(key, out var l), b = CityBuildings.LeftOut.ContainsKey(key);
                        if (!a && !b && t.fill.Count == 0) continue; nt++; nl += a ? l.Count : 0; nf += t.fill.Count;
                        w.Write(tx); w.Write(tz); Lots(byTile, key); Lots(CityBuildings.LeftOut, key); w.Write(t.fill.Count);
                        foreach (var h in t.fill) { V(h.c); V(h.u); w.Write(h.hu); w.Write(h.hv); w.Write(h.eaveH); w.Write(h.riseH); V(h.front); }
                    }
                w.Flush(); ms.Position = 8; w.Write(nt); w.Flush(); File.WriteAllBytes(file, ms.ToArray());
            }
            return (nt, nl, nf);
        }
    }
}
