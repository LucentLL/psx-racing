using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// A USED SET OF THE SHOP'S WHEELS AT THE SALVAGE YARD, some weeks (owner, 2026-12-31: aftermarket wheels in sizes). It comes in the size somebody else
    /// wanted: the yard asks less for an odd one, and what it does on HIS car stands beside the price. Nothing is stored but the week he bought one; what lies
    /// there follows from the week. Only wheels the shop sells. The yard always asks more than the shop gives for the same set (WheelSize.UsedShare).
    /// </summary>
    public static class UsedSets
    {
        const int Percent = 60;
        const float CommonShare = 0.72f, OddShare = 0.50f;
        static readonly string[] Sizes =
        {
            "15x7.0+35/15x7.0+35", "15x8.0+25/15x8.0+25", "16x7.0+40/16x7.0+40", "16x8.0+30/16x8.0+30", "17x7.5+40/17x7.5+40", "17x8.0+35/17x8.0+35", "17x9.0+25/17x9.0+25", "17x8.0+30/17x9.0+25", "18x8.5+35/18x8.5+35", "18x8.5+30/18x9.5+20", "18x9.5+15/18x10.5+15",
        };
        static int Week(LifeState s) => s.day / 7 + 1;

        /// <summary>The set that lies there this week, or null.</summary>
        public static string AtTheYard(LifeState s)
        {
            if (!PlaceShops.WheelsOn || s == null || s.usedSetWeek == Week(s)) return null; var kinds = WheelKinds.Stock(null); if (kinds.Count == 0) return null;
            var r = new System.Random(Week(s) * 7919 + 31); if (r.Next(100) >= Percent) return null; string key = WheelKinds.InPaint(kinds[r.Next(kinds.Count)], r.Next(WheelKinds.RarePaint)); return WheelSize.Read("@w:x::" + Sizes[r.Next(Sizes.Length)], out var z) ? WheelSize.Sized(key, z) : null;
        }
        public static int Price(LifeState s, string key) => !WheelSize.Read(key, out var z) ? 0 : Relations.Price(s, "junkyard", Mathf.RoundToInt(WheelKinds.Tag(s, null, null, key) * (WheelSize.Common(z) ? CommonShare : OddShare) / 5f) * 5);
        /// <summary>Paid; it hangs in his garage. The reason it was not, or null.</summary>
        public static string Buy(LifeState s, string key)
        {
            if (key == null || key != AtTheYard(s)) return "IT IS GONE"; int p = Price(s, key); if (p <= 0) return "IT IS GONE"; if (s.money < p) return "need " + MenuKit.Money(p);
            s.money -= p; s.wheelRack.Add(key); s.usedSetWeek = Week(s); if (s.calendarLog != null) s.calendarLog.Add(LifeRules.LogDate(Mathf.Max(1, s.day)) + ": a used set (" + WheelSets.Label(key).ToLowerInvariant() + ") from the yard - " + MenuKit.Money(p)); return null;
        }
    }
}
