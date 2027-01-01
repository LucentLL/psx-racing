using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.LifeSim
{
    /// <summary>ROLLING STOCK, the wheel shop (owner, 2026-12-30 and 12-31; PlaceShops.cs). LAB "wheelshop".</summary>
    public partial class LifeHomeScreen
    {
        void BuildWheelShop()
        {
            if (!PlaceShops.Up(PlaceShops.WheelsId)) { tab = "main"; BuildMain(); return; }
            ShopWays(Places.ById(PlaceShops.WheelsId));
        }

        void SiteWheels(ref float y, float px, float pw) => PcPara("Wheels for the car you have. We put them on it, you look, then you pay. The old set goes home with you.", 20, px, ref y, pw, PcInk);
    }
}
