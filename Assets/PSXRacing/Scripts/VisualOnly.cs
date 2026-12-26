using UnityEngine;
using PSXRacing.LifeSim;

namespace PSXRacing
{
    /// <summary>
    /// DAMAGE: VISUAL ONLY, IN THE CAREER TOO (owner, 2026-12-25: "A setting I've been meaning to add is an option for damage
    /// to be visual only"; before, only the arcade had the choice). SETTINGS > GAMEPLAY > DAMAGE, kept in the career's save
    /// (LifeState.damageVisualOnly; an older save reads FULL). At once, in the middle of a drive too (owner, 2026-12-26), and
    /// the same value as VEHICLE DAMAGE on the debug bench's RULES page, which has a third: OFF (DebugCarOps.DamageRule).
    ///
    /// The ledger books a hit as ever and then <see cref="Strip"/> leaves of it what can be SEEN: the dents and their panel,
    /// the glass, the lamps' glass, the scuffed paint. No bar, radiator, exhaust, alignment, bag, flood, no body points (a worn
    /// body lane rolls hidden faults later), no FAIL, no injury, no write-off (DamageLedger.LookOnly, CrashFates.AfterIncident).
    /// A curb strike on a rim is wear by driving and stays what it is.
    ///
    /// WHAT IS LEFT GOES ON ROWS OF THEIR OWN (<see cref="RowIds"/>), never on the real damage rows: a car that came out of a
    /// FULL crash keeps those as they are, a repair of one never does the other, and going back to FULL turns no old dent into
    /// a fault. They are known at once (nothing to find), have no effect on the road in either mode, cost what the bodywork
    /// costs and lower the price a little (<see cref="PriceOff"/>). The pictures read them as the row they look like
    /// (<see cref="BaseOf"/>); only a broken lamp stays LIT behind its broken glass (DamageLook.Look.lampGlass).
    /// </summary>
    public static class VisualOnly
    {
        public const string PanelId = "panel_look", LampId = "lamp_look", GlassId = "glass_look";
        public static readonly string[] RowIds = { PanelId, LampId, GlassId };

        /// <summary>The row in the menu: FULL, VISUAL ONLY.</summary>
        public static readonly string[] Names = { "FULL", "VISUAL ONLY" };
        public const string Blurb = "VISUAL ONLY: dents and broken glass show, but a crash never slows the car, ends the drive or hurts you. At once.";

        public static bool Is(string id) => id == PanelId || id == LampId || id == GlassId;

        /// <summary>The damage row this one looks like; every other id is its own.</summary>
        public static string BaseOf(string id) =>
            id == PanelId ? DamageModel.PanelId : id == LampId ? DamageModel.LampId : id == GlassId ? DamageModel.GlassId : id;

        /// <summary>The look of a damage row, null for one that is not a look.</summary>
        public static string LookOf(string id) =>
            id == DamageModel.PanelId ? PanelId : id == DamageModel.LampId ? LampId : id == DamageModel.GlassId ? GlassId : null;

        // ================= the setting =================
        /// <summary>Is there a career to set it for?</summary>
        public static bool Offered => Edition.HasCareer && LifeSimManager.Loaded != null && !string.IsNullOrEmpty(LifeSimManager.Loaded.playerName);
        public static bool In(LifeState s) => s != null && s.damageVisualOnly;
        public static string Label => DebugCarOps.DamageOff(LifeSimManager.Loaded) ? "OFF" : Names[In(LifeSimManager.Loaded) ? 1 : 0];

        /// <summary>FULL, VISUAL ONLY; in a debug career also OFF, as the bench has it.</summary>
        public static void Toggle()
        {
            var s = LifeSimManager.Loaded;
            if (s == null) return;
            DebugCarOps.NextDamageRule(s);
            LifeSimManager.Save();
        }

        /// <summary>Do the hits of the drive under way leave their look alone, as the switch stands now?</summary>
        public static bool Drives(CollisionResponder r) => r != null && r.Damage != null && r.Damage.LookOnly;

        // ================= the hit =================
        /// <summary>After the tables: only what can be seen stays, on the look's own rows.</summary>
        public static void Strip(Incident inc)
        {
            if (inc == null || inc.kind == DamageModel.KWheel) return;
            inc.look = true;
            var o = inc.outcome;
            o.bodyLoss = o.radiatorLoss = o.leakPctMin = 0f;
            o.alignSide = o.alignSeverity = 0;
            o.flood = o.hydrolock = false;
            int front = 0, rear = 0; bool rows = false;
            foreach (var r in o.rows)
                if (r.id == DamageModel.BarId) { if (r.zone == DamageModel.ZFront) front = Mathf.Max(front, r.stage); else if (r.zone == DamageModel.ZRear) rear = Mathf.Max(rear, r.stage); }
            bool f = front == 0, b = rear == 0;
            for (int i = o.rows.Count - 1; i >= 0; i--)
            {
                var r = o.rows[i];
                string id = LookOf(r.id);
                if (id == null) { if (!WheelScuff.Is(r.id)) o.rows.RemoveAt(i); continue; }
                r.id = id; rows = true;
                // (the bar behind it is no part here, but how far it went is in the picture: the sunken cover, the glass)
                if (id == PanelId && r.zone == DamageModel.ZFront) { r.bar = front; f = true; }
                if (id == PanelId && r.zone == DamageModel.ZRear) { r.bar = rear; b = true; }
                o.rows[i] = r;
            }
            // a dent stands while its place has a row: where only the bar had one, the cover gets it
            if (!f) o.rows.Add(new Row { id = PanelId, stage = 1, mag = 1.5f, zone = DamageModel.ZFront, side = inc.side, corner = -1, bar = front });
            if (!b) o.rows.Add(new Row { id = PanelId, stage = 1, mag = 1.5f, zone = DamageModel.ZRear, side = inc.side, corner = -1, bar = rear });
            // the paint of a dented place belongs to its row and comes back with it; only a graze without a dent wears the paint
            if (rows || !f || !b) o.paintLoss = 0f;
        }

        // ================= the car =================
        /// <summary>What a real row at the same place takes off the price already (a place is dented once).</summary>
        public static float RealMag(OwnedCar car, CarFault look)
        {
            float mag = 0f;
            string id = BaseOf(look.id);
            foreach (var f in car.faults)
                if (f != null && f.id == id && f.zone1 == look.zone1 && (look.zone1 != DamageModel.ZCorner || f.corner1 == look.corner1) &&
                    (look.zone1 != DamageModel.ZSide || f.hitSide == 0 || look.hitSide == 0 || f.hitSide == look.hitSide)) mag = Mathf.Max(mag, f.mag);
            return mag;
        }

        /// <summary>No more than this share of the price for all of it together.</summary>
        public const float MostOff = 0.15f;

        /// <summary>
        /// What the look rows take off the price (coordinator, 12-25: "at most what the body shop charges to take those dents out,
        /// and never more than about 15 %"; before, twelve hard hits took 62 %). Each row its share of <paramref name="whole"/>, the
        /// price of the undamaged car, but no more than its own repair at the mechanic's; all together no more than
        /// <see cref="MostOff"/> of what the car is worth without them. A place that is really damaged is dented once.
        /// </summary>
        public static float PriceOff(OwnedCar car, float whole)
        {
            if (!DamageHomes.On || car == null || car.faults == null || whole <= 0f) return 0f;
            float off = 0f;
            foreach (var f in car.faults)
            {
                if (f == null || !Is(f.id)) continue;
                float share = Mathf.Max(0f, f.mag - RealMag(car, f)) / 100f;
                if (share > 0f) off += Mathf.Min(whole * share, FaultCatalog.GetQuote(null, car, f, FaultCatalog.Venue.Mechanic).price);
            }
            if (off <= 0f) return 0f;
            float worth = whole * DamageHomes.ValueMult(car);
            return Mathf.Min(off, MostOff * worth, Mathf.Max(0f, worth - (1f - DamageHomes.ValueCap) * whole));
        }

        /// <summary>A look row is nothing to find: whoever stands by the car sees it.</summary>
        public static void Tell(CarFault f) { if (f != null) { f.hidden = false; f.diagnosed = true; } }
    }
}
