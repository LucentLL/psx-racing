using System.IO;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>The made-up houses of a box of tiles as the streets of now place them (MEDIANS, 2026-12-30), for charlotte_housestay.bytes (CityHouses.Stay.cs). Run it on TODAY's data with nothing
    /// switched on, once as it is and once with PSX_CITY_SMALLBLDG3=0. PSX_SIM_OUT = the file, PSX_HS_BOX = x0,z0,x1,z1 (tiles, both ends in).</summary>
    public static class HouseStayDump
    {
        public static void Run()
        {
            var q = System.Environment.GetEnvironmentVariable("PSX_HS_BOX").Split(','); int x0 = int.Parse(q[0]), z0 = int.Parse(q[1]), x1 = int.Parse(q[2]), z1 = int.Parse(q[3]);
            var map = CityMap.Get(); CityMeshes.HouseMixPrime(map); var trims = CityMeshes.NodeTrims(map); CityHouses.StayLog = new System.Collections.Generic.List<(CityBuildings.B b, bool left)>(); var proc = CityBuildings.Precompute(map); CityHouses.Bind(map, trims, proc);
            using (var w = new BinaryWriter(File.Create(System.Environment.GetEnvironmentVariable("PSX_SIM_OUT"))))
            {
                var l = CityHouses.StayLog.FindAll(r => { int x = Mathf.FloorToInt(r.b.pos.x / 256f), z = Mathf.FloorToInt(r.b.pos.y / 256f); return x >= x0 && x <= x1 && z >= z0 && z <= z1; });
                w.Write(l.Count); foreach (var (b, left) in l) { w.Write(b.pos.x); w.Write(b.pos.y); w.Write(b.yaw); w.Write(b.w); w.Write(b.d); w.Write(b.h); w.Write(b.style); w.Write(b.kind); w.Write((byte)(b.gable ? 1 : 0)); w.Write((byte)(left ? 1 : 0)); }
                var f = new System.Collections.Generic.List<CityHouses.House>(); for (int z = z0; z <= z1; z++) for (int x = x0; x <= x1; x++) f.AddRange(CityHouses.FillOf(map, x, z));
                w.Write(f.Count); foreach (var h in f) { w.Write(h.c.x); w.Write(h.c.y); w.Write(h.u.x); w.Write(h.u.y); w.Write(h.hu); w.Write(h.hv); w.Write(h.eaveH); w.Write(h.riseH); w.Write(h.front.x); w.Write(h.front.y); }
                Debug.Log($"[HouseStay] {map.edges.Length} streets; tiles {x0},{z0} to {x1},{z1}: {l.Count} houses along streets, {f.Count} in the blocks");
            }
        }
    }
}
