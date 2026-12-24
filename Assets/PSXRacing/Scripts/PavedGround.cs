using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// SOUNDS-1224: what a wheel off the road stands on, FOR THE EAR ONLY. The car knows the road by its layer. In
    /// Charlotte the lots, the yards behind the shops and the sidewalks are parts of the tile's "Ground" mesh, beside the
    /// lawn: a tyre there rolled on earth and stones and did not squeal.
    ///
    /// A ray of its own from each such wheel's contact patch tells the triangle, the triangle its submesh, and the
    /// submesh's material whether it is lawn or bed (<see cref="City.CityWorld.Earth"/>). All else in the city is paved.
    /// Nothing here is read by the physics: grip, <see cref="CarController.WheelContact.onRoad"/> and the marks stay the car's.
    /// Rays only for wheels off the road, only in the city, once a frame; no garbage once a tile is known.
    /// </summary>
    public static class PavedGround
    {
        struct Parts { public int[] from, end; public bool[] earth; }
        static readonly Dictionary<Collider, Parts> known = new Dictionary<Collider, Parts>();
        static readonly List<Material> mats = new List<Material>();
        static Collider last;
        static Parts lastParts;

        static CarController asked;
        static int askedAt = -1, mask;
        /// <summary>The ray: from this far above the contact patch to this far below it, m.</summary>
        const float Up = 0.25f, Down = 0.35f;

        /// <summary>One bit a wheel: on the ground, and on something hard (the road, or the city's paving).</summary>
        public static int Wheels(CarController car)
        {
            if (car == asked && Time.frameCount == askedAt) return mask;
            asked = car; askedAt = Time.frameCount; mask = 0;
            var world = City.CityWorld.Active;
            var wc = car.wheelContacts;
            for (int i = 0; i < wc.Length; i++)
                if (wc[i].grounded && (wc[i].onRoad || world != null && Under(world, wc[i].point, wc[i].normal, car.SuspensionMask))) mask |= 1 << i;
            return mask;
        }

        static bool Under(City.CityWorld world, Vector3 at, Vector3 up, int layers)
        {
            if (!Physics.Raycast(at + up * Up, -up, out RaycastHit hit, Up + Down, layers, QueryTriggerInteraction.Ignore)) return false;
            return Paved(world, hit.collider, hit.triangleIndex);
        }

        /// <summary>Is this triangle of this collider something hard? A collider that is no mesh, or not of the ground, is built: hard.</summary>
        public static bool Paved(City.CityWorld world, Collider c, int triangle)
        {
            if (!ReferenceEquals(c, last))
            {
                if (!known.TryGetValue(c, out lastParts))
                {
                    if (known.Count >= 64) known.Clear();   // (tiles that have gone)
                    known[c] = lastParts = Read(world, c);
                }
                last = c;
            }
            if (lastParts.end == null || triangle < 0) return true;
            int k = PartOf(lastParts.from, lastParts.end, triangle * 3);
            return k < 0 || !lastParts.earth[k];
        }

        /// <summary>Which part of a mesh an index falls in, by where each begins and ends; -1 = none.</summary>
        public static int PartOf(int[] from, int[] end, int index)
        {
            for (int k = 0; k < end.Length; k++) if (index >= from[k] && index < end[k]) return k;
            return -1;
        }

        static Parts Read(City.CityWorld world, Collider c)
        {
            var mesh = c is MeshCollider mc ? mc.sharedMesh : null;
            if (mesh == null || !c.TryGetComponent(out MeshRenderer r)) return default;
            r.GetSharedMaterials(mats);
            int n = Mathf.Min(mesh.subMeshCount, mats.Count);
            var p = new Parts { from = new int[n], end = new int[n], earth = new bool[n] };
            bool any = false;
            for (int k = 0; k < n; k++)
            {
                var s = mesh.GetSubMesh(k);
                p.from[k] = s.indexStart; p.end[k] = s.indexStart + s.indexCount;
                any |= p.earth[k] = world.Earth(mats[k]);
            }
            mats.Clear();
            return any ? p : default;
        }
    }
}

namespace PSXRacing.City
{
    public partial class CityWorld
    {
        /// <summary>SOUNDS-1224 (<see cref="PavedGround"/>): does this material of a tile's ground stand for grass or soil, in the season it wears now?</summary>
        internal bool Earth(Material m)
        {
            if (m == null) return false;
            if (m == MatFor(CityMeshes.Slot.Ground) || m == MatFor(CityMeshes.Slot.MedianBed)) return true;
            var lawn = CityLawnSet.Get();
            return lawn != null && lawn.mats != null && System.Array.IndexOf(lawn.mats, m) >= 0;
        }
    }
}
