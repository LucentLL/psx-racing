using System;
using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// THE BUILT-IN GRID (owner, 2026-12-05: every car wears one of his current models). A race the menus did
    /// not name a field for - an empty handoff, the title screen's attract race, a scene started on its own -
    /// used to race the scene's baked rivals in the default shell (rx7_fd, the pack's FD, not his). They now
    /// wear catalog cars, which under PSX_CARS_OWN all wear his models (CarModelLibrary.KeyFor).
    /// </summary>
    public static class RacerPool
    {
        static float PriceGap(int a, int b) => Mathf.Abs(Mathf.Log(Mathf.Max(1, a) / (float)Mathf.Max(1, b)));

        /// <summary>Up to <paramref name="need"/> race-legal road cars not in <paramref name="exclude"/>,
        /// nearest to <paramref name="referencePrice"/>, those at or under <paramref name="vmaxCap"/> first.</summary>
        public static List<CarSpec> NearestByPrice(int referencePrice, float vmaxCap, int need, ICollection<string> exclude)
        {
            var under = new List<CarSpec>();
            var over = new List<CarSpec>();
            if (CarCatalog.Ready)
                foreach (var c in CarCatalog.All)
                {
                    if (c == null || c.IsRaceCar || c.IsRallyCar || !CarModelLibrary.RaceLegal(c)) continue;
                    if (exclude != null && exclude.Contains(c.id)) continue;
                    (c.topSpeedMps <= vmaxCap + 1e-3f ? under : over).Add(c);
                }
            Comparison<CarSpec> near = (a, b) =>
            {
                int k = PriceGap(a.price, referencePrice).CompareTo(PriceGap(b.price, referencePrice));
                return k != 0 ? k : string.CompareOrdinal(a.id, b.id);
            };
            under.Sort(near);
            over.Sort(near);
            var res = new List<CarSpec>();
            foreach (var c in under) { if (res.Count >= need) break; res.Add(c); }
            foreach (var c in over) { if (res.Count >= need) break; res.Add(c); }
            return res;
        }

        /// <summary>Draw <paramref name="count"/> cars without replacement (the pool is consumed), a different
        /// shell for each while the pool has one. <paramref name="next"/>: n -> [0, n).</summary>
        public static List<CarSpec> Draw(List<CarSpec> pool, int count, Func<int, int> next)
        {
            var res = new List<CarSpec>();
            var shells = new HashSet<string>();
            var fresh = new List<int>();
            while (res.Count < count && pool.Count > 0)
            {
                fresh.Clear();
                for (int i = 0; i < pool.Count; i++)
                    if (!shells.Contains(CarModelLibrary.KeyFor(pool[i]))) fresh.Add(i);
                int pick = fresh.Count > 0 ? fresh[next(fresh.Count)] : next(pool.Count);
                var spec = pool[pick];
                pool.RemoveAt(pick);
                shells.Add(CarModelLibrary.KeyFor(spec));
                res.Add(spec);
            }
            return res;
        }

        /// <summary>The built-in grid's cars: around the player's car when one is named, else around a
        /// mid-price car; seeded, so a course always lines up the same cars.</summary>
        public static List<CarSpec> BuiltInField(CarSpec player, int count, int seed)
        {
            var res = new List<CarSpec>();
            if (count <= 0 || !CarCatalog.Ready) return res;
            int reference = player != null && player.price > 0 ? player.price : 30000;
            float cap = player != null && player.topSpeedMps > 1f ? player.topSpeedMps * 1.15f : float.MaxValue;
            var exclude = new HashSet<string>();
            if (player != null) exclude.Add(player.id);
            var pool = NearestByPrice(reference, cap, Mathf.Max(count * 2, count + 4), exclude);
            var rng = new System.Random(seed);
            return Draw(pool, count, n => rng.Next(n));
        }
    }
}
