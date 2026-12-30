using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// THE WAYS AN ENGINE CAN GO (owner, 2026-12-30: "Engine buildings should show multiple paths to peak power (Natural
    /// Aspirated, Turbo, and Supercharged (if possible))"): what each gives when it is fully built, what it still costs from
    /// where the engine stands today, what it closes and what the way back pays. The page that shows them side by side is
    /// LifeHomeScreen.EnginePaths.cs.
    ///
    /// No rule lives here. The ladders, the prices, the skill and every refusal are <see cref="Upgrades"/>'; power and torque
    /// come out of <see cref="EngineCurve"/>, the engine the race and the dyno run on, so that a boost that is not there yet,
    /// or a blower that fades, is in the numbers.
    /// </summary>
    public static class EnginePaths
    {
        public enum Path { Natural, Turbo, Blower }

        /// <summary>One way, for one car as it stands.</summary>
        public sealed class Row
        {
            public Path path;
            public string name, icon;
            /// <summary>The parts shop's line its first press opens (PartShop.Find). Null = this engine cannot go there.</summary>
            public string line;
            /// <summary>Why the game does not offer it for this model, in a sentence. Null = it does.</summary>
            public string never;
            /// <summary>The engine is on another way now: back to stock comes first.</summary>
            public bool shut;
            /// <summary>Something of it is fitted.</summary>
            public bool here;
            /// <summary>Stages fitted, and the one being fitted (0 = none).</summary>
            public int stage, coming;
            public bool Done => stage >= Upgrades.MaxStage && blowerPrice == 0;
            /// <summary>Fully built, at the crank: horsepower and Nm.</summary>
            public int hp, nm, hpRpm;
            /// <summary>The highest of the ways this car has.</summary>
            public bool most;
            /// <summary>What is still to pay from here, and the days of it on one work order at the shop (WorkOrder).</summary>
            public int diy, shop, days, jobs, skill;
            /// <summary>The blower's part of <see cref="diy"/>, 0 = none to buy.</summary>
            public int blowerPrice;
            /// <summary>The shop's job of putting the blower on (null: none).</summary>
            public PendingPart fan;
            /// <summary>What the parts of the whole way sell for when the engine goes back to stock; -1 = this engine cannot go back.</summary>
            public int back;
            /// <summary>How it drives, what it closes: a line each.</summary>
            public string drive, closes;
            /// <summary>Rpm across, horsepower up, fully built.</summary>
            public Vector2[] curve;
        }

        const float NmRpmPerHp = 7120.91f;   // (745.69987 W, 2 pi / 60)

        /// <summary>A stage of the ladder with these parts on it: the engine the race would build.</summary>
        static EngineCurve Engine(CarSpec spec, int stage, bool blower, bool kit) =>
            EngineCurve.Of(spec, new CarTune.Stages { power = stage }, blower, kit);

        /// <summary>
        /// Peak power (horsepower) and torque (Nm) at the crank: the shop's own figures for the stage, times what the engine
        /// makes of them with the boost its revs allow and with a blower's gain where it has one. Without either it is the figure itself.
        /// </summary>
        public static void Peak(CarSpec spec, int stage, bool blower, bool kit, out int hp, out int nm, out int hpRpm)
        {
            stage = CarTune.Clamp(stage);
            int ps = spec.IsBuiltToTune ? spec.hp : spec.HpAtStage(stage, kit);
            nm = spec.IsBuiltToTune ? spec.peakTorqueNm : spec.TorqueAtStage(stage, kit);
            var gain = blower && !kit && spec.CanFitTurboKit ? BlowerGain(spec) : Gain(Engine(spec, stage, blower, kit));
            hp = CarSpec.ToHp(Mathf.RoundToInt(ps * gain.x));
            nm = Mathf.RoundToInt(nm * gain.y);
            hpRpm = Mathf.RoundToInt(gain.z);
        }

        /// <summary>Peak power and peak torque over the sheet curve's own (1 = the same), and the rpm of the most power.</summary>
        static Vector3 Gain(EngineCurve e)
        {
            float p0 = 0f, p = 0f, t0 = 0f, t = 0f, at = 0f;
            if (e.rpm != null)
                for (int i = 0; i < e.rpm.Length; i++)
                {
                    float r = e.rpm[i], made = e.Crank(r, 1f, e.Share(e.FullBoost(r)));
                    p0 = Mathf.Max(p0, e.nm[i] * r); t0 = Mathf.Max(t0, e.nm[i]);
                    t = Mathf.Max(t, made);
                    if (made * r > p) { p = made * r; at = r; }
                }
            return new Vector3(p0 > 0f ? p / p0 : 1f, t0 > 0f ? t / t0 : 1f, at);
        }

        static readonly Dictionary<string, Vector3> blowerGains = new Dictionary<string, Vector3>();

        /// <summary>
        /// What a blower makes of this engine's peak power (x) and torque (y), and where (z, rpm). It is the same share at every
        /// stage: a stage scales the whole curve, the blower works on what is there. Every page that prints a car's power reads
        /// it through Upgrades.EffectiveHp, so one car has one figure.
        /// </summary>
        public static Vector3 BlowerGain(CarSpec spec)
        {
            string key = spec.TurboOff ? spec.id + " (turbo off)" : spec.id;
            if (!blowerGains.TryGetValue(key, out var g)) blowerGains[key] = g = Gain(Engine(spec, 0, true, false));
            return g;
        }

        /// <summary>The same for a car as it stands: everything that is bolted on, nothing that is wrong with it.</summary>
        public static void Now(OwnedCar car, CarSpec spec, out int hp, out int nm) =>
            Peak(CarCatalog.As(spec, car.turboOff), Upgrades.GetStage(car, Upgrades.Kind.Power), car.supercharged && !car.turbo, car.turbo, out hp, out nm, out _);

        /// <summary>Horsepower at the crank against the revs, the pedal down, from a little over idle to the limiter.</summary>
        public static Vector2[] Curve(CarSpec spec, int stage, bool blower, bool kit)
        {
            var e = Engine(spec, stage, blower, kit);
            const int N = 48;
            var r = new Vector2[N + 1];
            float a = Dyno.From(e), z = Mathf.Max(a + 500f, e.limiter);
            for (int i = 0; i <= N; i++)
            {
                float rpm = Mathf.Lerp(a, z, i / (float)N);
                r[i] = new Vector2(rpm, e.Crank(rpm, 1f, e.Share(e.FullBoost(rpm))) * rpm / NmRpmPerHp);
            }
            return r;
        }

        public static Vector2[] CurveNow(OwnedCar car, CarSpec spec) =>
            Curve(CarCatalog.As(spec, car.turboOff), Upgrades.GetStage(car, Upgrades.Kind.Power), car.supercharged && !car.turbo, car.turbo);

        /// <summary>The way a car's engine is on. A stock one is on none: null.</summary>
        public static Path? On(OwnedCar car, CarSpec spec)
        {
            if (car == null || spec == null) return null;
            spec = CarCatalog.As(spec, car.turboOff);
            if (spec.IsTurbo || car.turbo) return Path.Turbo;
            if (spec.IsSupercharged || car.supercharged) return Path.Blower;
            return Upgrades.GetStage(car, Upgrades.Kind.Power) > 0 ? Path.Natural : (Path?)null;
        }

        /// <summary>The sheet the engine is on when it goes that way; null = the game does not offer it.</summary>
        public static CarSpec SheetOf(CarSpec spec, Path p)
        {
            var fac = spec.Factory;
            if (fac.CanFitTurboKit) return fac;
            if (p == Path.Turbo) return fac.IsTurbo ? fac : null;
            return fac.IsTurbo ? fac.WithoutTurbo : p == Path.Blower && fac.IsSupercharged ? fac : null;
        }

        /// <summary>Horsepower fully built on that way, 0 = not offered.</summary>
        public static int Full(CarSpec spec, Path p)
        {
            var on = SheetOf(spec, p);
            if (on == null) return 0;
            Peak(on, Upgrades.MaxStage, p == Path.Blower && on.CanFitTurboKit, p == Path.Turbo && !on.IsTurbo, out int hp, out _, out _);
            return hp;
        }

        /// <summary>The three, always all of them and always in this order: one that is not offered for an engine says why.</summary>
        public static List<Row> For(LifeState s, OwnedCar car, CarSpec spec)
        {
            var rows = new List<Row>();
            foreach (Path p in new[] { Path.Natural, Path.Turbo, Path.Blower }) rows.Add(Of(s, car, spec, p));
            Row top = null;
            foreach (var r in rows) if (r.never == null && (top == null || r.hp > top.hp)) top = r;
            int able = rows.FindAll(r => r.never == null).Count;
            if (top != null && able > 1) top.most = true;
            foreach (var r in rows) if (r.most) r.drive = "MOST POWER. " + r.drive;
            return rows;
        }

        static Row Of(LifeState s, OwnedCar car, CarSpec given, Path p)
        {
            // (own: the factory chose its way and the game has no figures for another; turned: the factory's turbo can come off)
            var fac = given.Factory;
            bool kit = p == Path.Turbo && !fac.IsTurbo, own = !given.ThreeWays, turned = fac.IsTurbo && !own;
            var spec = SheetOf(given, p);
            var r = new Row
            {
                path = p,
                name = p == Path.Natural ? "NATURALLY ASPIRATED" : p == Path.Turbo ? "TURBO" : "SUPERCHARGED",
                icon = p == Path.Natural ? "engine" : p == Path.Turbo ? "turbo" : "blower",
                drive = p == Path.Natural ? "PULLS TO THE TOP, NO LAG" : p == Path.Turbo ? "LAG FIRST, THEN THE BOOST" : "PULLS FROM IDLE, FADES AT THE TOP",
            };
            if (spec == null)
            {
                // (Such engines are built both ways in real life. What is missing is ours: the catalog has their figures with the factory's boost only.)
                r.never = fac.IsTurbo ? "The game has no figures yet for this engine without its turbo." : "The game has no figures yet for this engine without its blower.";
                return r;
            }

            int fitted = Upgrades.GetStage(car, Upgrades.Kind.Power);
            var job = Upgrades.PendingFor(s, car, Upgrades.Kind.Power);
            var fan = r.fan = own ? null : Upgrades.ModJob(s, car, Upgrades.Mod.Supercharger);   // (a blower the shop is putting on)
            bool blower = p == Path.Blower && !own;
            r.line = p == Path.Turbo ? kit ? "turbo_kit" : "engine_boost" : p == Path.Natural || own ? "engine_na" : "supercharger";
            bool off = car.turboOff || job != null && job.turboOff || fan != null;
            r.shut = !own && (turned ? p == Path.Turbo ? off : !off && (fitted > 0 || job != null)
                                     : kit ? !car.turbo && (fitted > 0 || car.supercharged || job != null || fan != null) : car.turbo);
            r.stage = r.shut ? 0 : fitted;
            r.coming = r.shut || job == null ? 0 : job.upgradeStage;
            r.here = !r.shut && (p == Path.Turbo ? fitted > 0 : p == Path.Blower ? own ? fitted > 0 : car.supercharged : fitted > 0 && !car.supercharged);

            Peak(spec, Upgrades.MaxStage, blower, kit, out r.hp, out r.nm, out r.hpRpm);
            r.curve = Curve(spec, Upgrades.MaxStage, blower, kit);

            // What is still to pay: a stage that is booked is paid for.
            int whole = 0;
            var work = new List<float>();
            for (int from = 0; from < Upgrades.MaxStage; from++)
            {
                var plan = Upgrades.PlanFrom(s, car, spec, Upgrades.Kind.Power, from, kit);
                if (!plan.valid) continue;
                whole += plan.diyPrice / 2;
                if (from < Mathf.Max(r.stage, r.coming)) continue;
                r.diy += plan.diyPrice; r.shop += plan.shopPrice; work.Add(plan.work); r.jobs++;
                r.skill = Mathf.Max(r.skill, plan.skillReq);
            }
            if (blower)
            {
                bool on = car.supercharged;
                car.supercharged = false;   // (quoted as if not fitted: OfferFor answers INSTALLED otherwise)
                var o = Upgrades.OfferFor(s, car, spec, Upgrades.Mod.Supercharger);
                car.supercharged = on;
                whole += o.price / 2;
                if (!on && fan == null) { r.blowerPrice = o.price; r.shop += o.price + Mathf.RoundToInt(o.price * WorkOrder.ShopLabor); work.Add(WorkOrder.ModDays(Upgrades.Mod.Supercharger)); r.diy += o.price; r.skill = Mathf.Max(r.skill, o.skillReq); }
            }
            r.days = WorkOrder.Days(null, null, 0, work, null);   // (all of them on one work order)
            r.back = own ? -1 : whole;
            r.closes = own ? "THE ONLY WAY OFFERED SO FAR"
                     : turned && p != Path.Turbo ? (car.turboOff ? "THE TURBO IS OFF. " : "THE TURBO COMES OFF. ") + (p == Path.Blower ? "TAKES EVERY NA STAGE" : car.supercharged ? "YOUR BLOWER STAYS ON" : "A BLOWER CAN STILL GO ON")
                     : p == Path.Natural ? car.supercharged ? "CLOSES TURBO. YOUR BLOWER STAYS ON" : "CLOSES TURBO. A BLOWER CAN STILL GO ON"
                     : p == Path.Turbo ? "CLOSES THE OTHER TWO" : "CLOSES TURBO. TAKES EVERY NA STAGE";
            return r;
        }
    }
}
