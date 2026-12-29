using UnityEngine;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// What colour a car is, and how to change it.
    ///
    /// The owner's ask: "currently there is no option to change the paint
    /// color of cars even though they have multiple options." Both halves were
    /// true. Every shell the vehicle pack ships is baked with a handful of
    /// liveries — <see cref="CarModelDef.skinMaterials"/>, with a name and a
    /// mean colour for each — and the only thing that had ever chosen between
    /// them was <see cref="CarModelDef.SkinFor"/>, matching the catalog's
    /// nominal colour once at spawn. The player had no say at all.
    ///
    /// So there is now ONE answer to "what colour is this car", and this is
    /// it. That matters more than it looks: before this, an owned car was
    /// coloured by three different salts in three different places — CarBody
    /// salted off the SPEC id for the grid, GarageWorld off the OWNED CAR id
    /// for the bay it stood in, and the turntable off the spec again — so a
    /// car could be silver on the menu, blue in the garage and silver again on
    /// track, and nothing in the code claimed otherwise. Everything that draws
    /// a car the player OWNS goes through <see cref="SkinFor"/> now.
    ///
    /// The override is stored as a NAME rather than an index. Indices are
    /// positions in a baked array, and the array is rebuilt from the pack
    /// every time CarModelBaker runs: a save holding "3" would silently become
    /// a different colour the day a livery was added, whereas a save holding
    /// "midnight_purple" either finds it or falls back to the factory answer.
    /// </summary>
    public static class Paint
    {
        /// <summary>What a full respray costs before the per-car multiplier.
        /// Six times PAINT TOUCH-UP, because it is the whole car rather than
        /// the corner somebody scuffed, and because a colour change should be
        /// a decision rather than something you do while you wait.</summary>
        public const int RespraySpend = 380;

        /// <summary>The shell this car wears, or null when the model library
        /// has nothing for it.</summary>
        public static CarModelDef DefFor(CarSpec spec) =>
            spec != null ? CarModelLibrary.LoadFor(spec)
                         : CarModelLibrary.Load(CarModelLibrary.Default);

        /// <summary>
        /// The livery a car left the factory in: the catalog colour matched
        /// against the shell's baked liveries.
        ///
        /// The salt is the SPEC id, which is CarBody's — a car's default
        /// colour is a property of what it is, not of which copy of it the
        /// player happens to own.
        /// </summary>
        public static int FactorySkin(CarSpec spec, CarModelDef def)
        {
            if (def == null || def.SkinCount == 0) return 0;
            return def.SkinFor(spec != null ? spec.color : null,
                               spec != null && spec.id != null
                                   ? Mathf.Abs(spec.id.GetHashCode()) % 97 : 0);
        }

        /// <summary>The livery this car is wearing RIGHT NOW: the respray if
        /// there has been one and the shell still has that colour, the factory
        /// answer otherwise.</summary>
        public static int SkinFor(OwnedCar car, CarSpec spec, CarModelDef def)
        {
            if (def == null || def.SkinCount == 0) return 0;
            if (car != null && !string.IsNullOrEmpty(car.paintSkin))
            {
                int i = IndexOf(def, car.paintSkin);
                if (i >= 0) return i;
            }
            return FactorySkin(spec, def);
        }

        /// <summary>The same question when the caller has only the car.</summary>
        public static int SkinFor(OwnedCar car)
        {
            var spec = car != null ? CarCatalog.Get(car.specId) : null;
            return SkinFor(car, spec, DefFor(spec));
        }

        /// <summary>A saved colour as an index: a livery's name, or "#RRGGBB" for a mixed one (PaintMix) - which is the nearest
        /// baked livery while the sliders are switched off or on a shell they do not work on.</summary>
        public static int IndexOf(CarModelDef def, string skinName)
        {
            if (def == null || def.skinNames == null || string.IsNullOrEmpty(skinName)) return -1;
            if (PaintMix.TryParse(skinName, out int mix))
                return PaintMix.On && PaintMix.Can(def) ? mix : def.SkinCount > 0 ? PaintMix.NearestBaked(def, mix) : -1;
            for (int i = 0; i < def.skinNames.Length; i++)
                if (def.skinNames[i] == skinName) return i;
            return -1;
        }

        /// <summary>The livery's baked name, tidied for a menu row: the pack
        /// writes them as file stems ("midnight_purple"), and a colour chart
        /// with underscores in it reads as a debug dump.</summary>
        public static string LabelOf(CarModelDef def, int skin)
        {
            if (PaintMix.IsMix(skin)) return PaintMix.NameOf(skin);
            if (def == null || def.skinNames == null ||
                skin < 0 || skin >= def.skinNames.Length) return "FACTORY";
            string raw = def.skinNames[skin];
            if (string.IsNullOrEmpty(raw)) return "FACTORY";
            // MENUS-1222: "hatch_93_red_512x256" is RED, where no other finish of this car is the same word.
            string word = Showroom.PaintName(def, skin);
            if (word != null)
            {
                bool only = true;
                for (int i = 0; i < def.skinNames.Length; i++) if (i != skin && Showroom.PaintName(def, i) == word) only = false;
                if (only) return word;
            }
            else if (PaintMix.BakedName(def, skin) is string byPaint) return byPaint;   // (a file's name is no color: "GTR 99 512X256")
            return raw.Replace('_', ' ').Replace('-', ' ').ToUpperInvariant();
        }

        /// <summary>The swatch. Baked per livery by CarModelBaker as the mean
        /// colour of the sheet, which is the only honest answer for a texture
        /// that carries a whole car on it.</summary>
        public static Color ColorOf(CarModelDef def, int skin)
        {
            if (PaintMix.IsMix(skin)) return PaintMix.ColorOf(skin);
            if (def == null || def.skinColors == null ||
                skin < 0 || skin >= def.skinColors.Length)
                return new Color(0.5f, 0.5f, 0.5f);
            var c = def.skinColors[skin];
            c.a = 1f;
            return c;
        }

        /// <summary>
        /// MENUS-1222: the swatch a page shows. The sheet's mean is a car with its glass, tyres and seams in it, so a
        /// bright red car had a brown-red patch beside it. The paint's own name settles the greys; a colour gets back
        /// the light and strength the mean took from it.
        /// </summary>
        public static Color SwatchOf(CarModelDef def, int skin)
        {
            if (PaintMix.IsMix(skin)) return PaintMix.ColorOf(skin);
            var mean = ColorOf(def, skin);
            string word = Showroom.PaintName(def, skin) ?? "";
            bool Has(string w) => word.IndexOf(w, System.StringComparison.Ordinal) >= 0;
            if (Has("WHITE") || Has("PEARL") || Has("CREAM")) return new Color(0.90f, 0.90f, 0.87f);
            if (Has("SILVER")) return new Color(0.70f, 0.72f, 0.75f);
            if (Has("BLACK")) return new Color(0.10f, 0.10f, 0.115f);
            Color.RGBToHSV(mean, out float hue, out float sat, out float val);
            if (Has("GREY") || sat < 0.10f) return Color.HSVToRGB(hue, sat, Mathf.Clamp(val * 1.35f, 0.12f, 0.85f));
            return Color.HSVToRGB(hue, Mathf.Clamp01(sat * 1.35f + 0.10f), Mathf.Clamp(val * 1.8f, Has("DARK") || Has("MIDNIGHT") || Has("NAVY") ? 0.30f : 0.50f, 0.88f));
        }

        /// <summary>What the body shop wants for it. The same
        /// clamp(sqrt(price/15000), 0.6, 3.5) curve every other service on a
        /// car uses, so a respray on an exotic costs more than one on a beater
        /// without becoming a different order of magnitude.</summary>
        public static int Cost(OwnedCar car) =>
            car == null ? RespraySpend   // integrate1: at the paint-like place's own price
                        : HomeCalls.PlacePrice(HomeCalls.PricePlaceFor(car, CarWhere.VenuePaint), LifeRules.ServiceListCost(car, RespraySpend));

        /// <summary>How long the booth keeps the car: dropped off today, back
        /// first thing tomorrow. A real respray is a week; this is one night,
        /// because most careers own exactly one car and a week without it is a
        /// week without the job.</summary>
        public const int ResprayDays = 1;

        /// <summary>
        /// What a finished respray does to the car besides its colour: fresh panels, no road dirt (no shop sprays over it) and
        /// the finish's own faults gone. Rust, dents and every other row stay. ONE rule for the job itself
        /// (LifeRules.TickPendingParts) and for the paint page's turntable (<see cref="AsDelivered"/>): it shows what is paid for.
        /// </summary>
        public static void Finish(OwnedCar car)
        {
            car.paint = 100f;
            car.dirt = 0f;
            // R0b: the FINISH rows (the clear coat) - no row was ever on the "paint" lane, so this cleared nothing.
            // Rust under fresh paint stays. PSX_FAULT_BYCLASS=0: the lane.
            if (FaultLeaks.ByClassOn) car.faults.RemoveAll(FaultClass.ClearedByRespray);
            else car.faults.RemoveAll(x => x.stat == "paint");
        }

        /// <summary>A copy of the car as the shop hands it back, for a picture only: the car in the save is not touched.</summary>
        public static OwnedCar AsDelivered(OwnedCar car)
        {
            if (car == null) return null;
            var c = JsonUtility.FromJson<OwnedCar>(JsonUtility.ToJson(car));
            if (c.faults == null) c.faults = new System.Collections.Generic.List<CarFault>();
            Finish(c);
            c.wet = 0f;   // a night in the shop: dry
            return c;
        }

        /// <summary>The car a page shows in <paramref name="skin"/>: today's car in the paint it wears (or none asked for), the
        /// delivered one in any other.</summary>
        public static OwnedCar Previewed(OwnedCar car, CarSpec spec, int skin) =>
            car == null || skin < 0 || skin == SkinFor(car, spec, DefFor(spec)) ? car : AsDelivered(car);

        /// <summary>The respray this car is in the booth for, or null.</summary>
        public static PendingPart InBooth(LifeState s, OwnedCar car) =>
            s == null || car == null ? null
            : s.pendingParts.Find(p => p != null && p.carId == car.id && p.IsRespray);

        /// <summary>
        /// Book it in.
        ///
        /// A respray is a REFINISH as well as a colour change — the car comes
        /// back with fresh paint on it — so it clears the paint stat's wear
        /// and any fault filed against paint, exactly as PAINT TOUCH-UP does.
        /// Charging for a colour change and leaving the panels looking rough
        /// would be selling half a job.
        ///
        /// IT TAKES THE CAR. It used to happen on the press; now the car is AT
        /// COLOURWORKS until the morning (see <see cref="CarWhere"/>), and the
        /// colour, the fresh panels and the cleared faults all land when the
        /// job is done — LifeRules.TickPendingParts does the work this method
        /// used to, off the livery name carried on the job.
        ///
        /// Returns null on success, or the reason it did not happen.
        /// </summary>
        public static string Respray(LifeState s, OwnedCar car, int skin)
        {
            if (s == null || car == null) return "no car";
            var spec = CarCatalog.Get(car.specId);
            var def = DefFor(spec);
            if (def == null || def.SkinCount == 0) return "no colors for this shell";
            bool mix = PaintMix.IsMix(skin);
            if (mix ? !PaintMix.On || !PaintMix.Can(def) : skin < 0 || skin >= def.SkinCount) return "no such color";
            if (InBooth(s, car) != null) return "already in the booth";
            string elsewhere = CarWhere.RefuseWork(s, car, CarWhere.VenuePaint);
            if (elsewhere != null) return elsewhere;

            // A club PAINT perk (Clubs.Perks) on a car that club takes.
            int price = Clubs.PaintPrice(s, car, Cost(car));
            string unpaid = ShopTalk.Pay(s, car, CarWhere.VenuePaint, price, "REPAINT");   // v36
            if (unpaid != null) return unpaid;
            // Same sweep BuyService does on the paint lane, and with the same
            // two exemptions: an upgrade build and a salvage part are things
            // the player has already paid for, not appointments to cancel.
            s.pendingParts.RemoveAll(p => p.carId == car.id && p.stat == "paint" &&
                                          !p.IsUpgrade && !p.IsYardPart && !(BodyShop.On && p.venue == CarWhere.VenuePaint));   // (life148: the body work under it is not swept away)
            s.pendingParts.Add(new PendingPart
            {
                carId = car.id,
                faultId = "",
                label = "REPAINT — " + LabelOf(def, skin),
                stat = "paint",
                add = 0,
                readyDay = BodyShop.MetalDay(s, car) + ResprayDays,   // (life148: after the body work, when there is any)
                readySlot = LifeRules.MorningSlot,
                venue = CarWhere.VenuePaint,
                paintSkin = mix ? PaintMix.SaveName(skin) : def.skinNames != null && skin < def.skinNames.Length
                    ? def.skinNames[skin] : "",
            });
            s.calendarLog.Add(LifeRules.LogDate(s.day) + ": booked a repaint, " +
                              LabelOf(def, skin).ToLowerInvariant() + " — " +
                              MenuKit.Money(price));
            LifeRules.DropOff(s, car, CarWhere.VenuePaint);
            return null;
        }
    }
}
