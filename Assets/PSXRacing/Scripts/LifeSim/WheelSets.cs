namespace PSXRacing.LifeSim
{
    /// <summary>
    /// Sets of wheels as things the player owns (owner, 2026-11-06): any car's
    /// wheels come off, go on the rack, and go on any other car, resized to it.
    /// No lug patterns and no "wrong size". A set is named by the shell it came
    /// from, because a shell carries one wheel mesh and its sheet.
    /// </summary>
    public static class WheelSets
    {
        /// <summary>The shell whose wheels this car wears.</summary>
        public static string Current(OwnedCar car, CarSpec spec) =>
            WheelKinds.Worn(car, !string.IsNullOrEmpty(car.wheelKey) ? car.wheelKey : CarModelLibrary.KeyFor(spec));

        /// <summary>What a set is called: the shell's own generic name.</summary>
        public static string Label(string key)
        {
            var def = CarModelLibrary.Load(key);
            return (def != null && !string.IsNullOrEmpty(def.displayName) ? def.displayName : key).ToUpperInvariant();
        }

        /// <summary>Whether a set can go on now. One wheel after the other, with the small jack and the wheel brace every car
        /// carries (12-31, when the floor jack became a thing to buy): that takes no tool of his own. Only a car with no
        /// wheels at all has to be up for it, and it is: it came home on stands.</summary>
        public static bool CanFit(LifeState s, OwnedCar car) =>
            !CarWhere.Away(s, car) && (!car.noWheels || Toolbox.RaiseOf(s, car) != Toolbox.Raise.Ground);

        /// <summary>Whether all four can be off it at once, to see the brakes or to store the set: the car up, and a wrench. (With
        /// none on it: whether it is up.)</summary>
        public static bool CanTakeOff(LifeState s, OwnedCar car) =>
            car.noWheels ? CanFit(s, car) : !CarWhere.Away(s, car) && Inspection.WheelsComeOff(Toolbox.AccessFor(s, car));

        /// <summary>Why a set cannot go on this car, in capitals; null: it can. Only a set in a size of its own can be wrong for a car, and it is judged for every
        /// car anew. One that sticks out or rubs goes on: <see cref="Note"/> has told him.</summary>
        public static string NoFit(CarSpec spec, string key) { var v = WheelFit.Of(spec, key); return v.Goes ? null : v.why; }
        /// <summary>What a set in a size does on this car, to put behind its name; nothing for a set that fits every car.</summary>
        public static string Note(CarSpec spec, string key) => WheelSize.Has(key) ? "  ·  " + WheelFit.Of(spec, key).why : "";

        public static void Store(LifeState s, OwnedCar car, CarSpec spec)
        {
            if (car.noWheels) return;
            Rims(s, car, Current(car, spec), null, true); s.wheelRack.Add(Current(car, spec));   // (the car still knows which ones were on it: PUT BACK, and the weight of the next set)
            car.noWheels = car.wheelsTaken = true;
        }

        /// <summary>Curb rash is a row of the car (WheelScuff), but it is in the rim: it goes into storage with the set that has it, and comes back with it.
        /// <paramref name="keep"/> false: only this copy of the car changes (a set that is looked at in the shop).</summary>
        public static void Rims(LifeState s, OwnedCar car, string had, string key, bool keep)
        {
            var rows = car.faults.FindAll(f => f != null && f.id != null && f.id.StartsWith(WheelScuff.Id)); car.faults.RemoveAll(f => rows.Contains(f)); if (s.rackRash == null) s.rackRash = new System.Collections.Generic.List<RackRash>();
            if (keep && rows.Count > 0) s.rackRash.Add(new RackRash { key = had, rows = rows }); var r = key == null ? null : s.rackRash.FindLast(x => x != null && x.key == key && x.rows != null); if (r == null) return; Scratches(s, car, r); if (keep) s.rackRash.Remove(r);
        }
        /// <summary>The scratches of a set onto the car it goes on. Each keeps the cause, the day and the mileage it was made with; one that never had any (an old career) says so.</summary>
        public static void Scratches(LifeState s, OwnedCar car, RackRash r)
        {
            foreach (var f in r.rows) if (FaultCause.Missing(f)) FaultCause.Stamp(f, FaultCause.Legacy, s.day, car.odoMiles);
            car.faults.AddRange(r.rows);
        }

        /// <summary>Off the rack and onto the car; whatever it wore takes the
        /// rack's place.</summary>
        public static void Fit(LifeState s, OwnedCar car, CarSpec spec, string key, bool brandNew = false)
        {
            if (NoFit(spec, key) != null || !s.wheelRack.Remove(key)) return;
            string had = Current(car, spec);
            if (!car.noWheels) s.wheelRack.Add(had);
            WheelKinds.Wear(car, spec, key, had); Rims(s, car, had, brandNew ? null : key, true);   // (a set bought this minute has no scratches, whatever lies in storage)
            car.noWheels = car.wheelsTaken = false;
        }
    }
}
