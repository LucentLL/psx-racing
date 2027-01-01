using System;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// WHAT A FACTORY TURBO ENGINE IS WITHOUT ITS TURBO (owner, 2026-12-30: "Engine buildings should show multiple paths to
    /// peak power (Natural Aspirated, Turbo, and Supercharged (if possible))"). The catalog knows such an engine with its
    /// boost only. One line of <see cref="Lines"/> per engine says what it makes without: from then on its cars have the other
    /// ways as well, in the shop, on the road, on the dyno and in the ear. An engine without a line stays NOT OFFERED YET. Since
    /// 12-31 all 109 factory turbo road cars have one. A blower is offered only where somebody would really put one on (<see cref="Line.noBlower"/>).
    ///
    /// A line is one of two kinds:
    ///   <see cref="Sister"/>  the factory sold the same engine without a turbo in a car of the catalog: that car's sheet,
    ///                         the one nearest in years.
    ///   <see cref="Figures"/> power and torque with their revs, redline, limiter, what a full build without boost reaches,
    ///                         and where the figures are from.
    ///
    /// The answer is a sheet like any other (<see cref="CarSpec.WithoutTurbo"/>): the same car, another engine in it. Nothing
    /// that reads a sheet has to know. Its drag stays the car's: the top speed follows the cube root of the power.
    /// </summary>
    public static class EngineNatural
    {
        public sealed class Line
        {
            /// <summary>The engine: the maker's word in the catalog id, the sheet's engine type and its cubic centimetres.</summary>
            public string maker, type;
            public int cc;
            public bool sister;
            /// <summary>A sister sold under another name: her maker's word. Empty = the same.</summary>
            public string sisterMaker;
            /// <summary>Metric horsepower and Nm, as the catalog has them. <see cref="built"/> = the fourth stage without boost.</summary>
            public int hp, hpRpm, nm, nmRpm, redline, limiter, built;
            /// <summary>Where the figures are from. An estimate says so.</summary>
            public string from;
            /// <summary>Why no blower is offered for it, as the engine's page says it. Null = one is.</summary>
            public string noBlower;

            public bool Fits(CarSpec s) => Is(s, maker);
            public bool FitsSister(CarSpec s) => sister && Is(s, string.IsNullOrEmpty(sisterMaker) ? maker : sisterMaker);
            bool Is(CarSpec s, string word) => s != null && s.dispCc == cc && s.eType == type && s.id != null && s.id.StartsWith(word + "_", StringComparison.Ordinal);
        }

        public static Line Sister(string maker, string type, int cc, string of = "") => new Line { maker = maker, type = type, cc = cc, sister = true, sisterMaker = of, from = "the catalog's sheet of the same engine without a turbo" };

        public static Line Figures(string maker, string type, int cc, int hp, int hpRpm, int nm, int nmRpm, int redline, int limiter, int built, string from, bool blower = true) =>
            new Line { maker = maker, type = type, cc = cc, hp = hp, hpRpm = hpRpm, nm = nm, nmRpm = nmRpm, redline = redline, limiter = limiter, built = built, from = from, noBlower = blower ? null : NoKit };

        const string NoKit = "Nobody sells a blower for this engine. If you want boost, keep its turbo.";

        // ---- what a full build without boost reaches (12-31) --------------------------------------------------------
        //
        // The ladder used to give every small engine half as much again: a Civic SiR-II 251 hp where 211 is right, an AE86 191.
        // An engine without boost is held by the air it breathes, and the measure of that is the mean pressure its torque stands
        // for. So: the torque up to the pressure below, the revs up a tenth, and never more than the share the ladder gave.

        /// <summary>Mean pressure (bar) of a full build without boost: overhead cams, pushrods, a rotary (two turns of the shaft are four chambers a rotor).</summary>
        public const float CamBar = 14.5f, PushrodBar = 12.5f, RotaryBar = 11f;
        /// <summary>How much higher such an engine turns.</summary>
        public const float BuiltRevs = 1.10f;

        /// <summary>The mean pressure of a sheet's torque peak, bar; 0 = the catalog has no cubic centimetres of it.</summary>
        public static float Bar(CarSpec s)
        {
            float cc = s.dispCc * (s.IsRotary ? 4f : 1f);
            return cc > 0f ? s.peakTorqueNm * 4f * Mathf.PI / (cc * 0.1f) : 0f;
        }

        /// <summary>Metric horsepower of a full build without boost, for a road car without boost of its own.</summary>
        public static int FullBuild(CarSpec s)
        {
            int share = Mathf.RoundToInt(s.hp + (s.builtHp - s.hp) * CarTune.NaPathShare);
            float bar = Bar(s);
            if (bar <= 0f) return share;
            // (a sheet that says "-" for its valves: the three there are, the Alpine A110, the Cuda 440 and the TVR V8 S, have pushrods)
            float most = s.IsRotary ? RotaryBar : s.eType != null && s.eType.Contains("OHC") ? CamBar : PushrodBar;
            return Mathf.Min(share, Mathf.RoundToInt(s.hp * Mathf.Max(1f, most / bar) * BuiltRevs));
        }

        // "Factory" below = figures printed for the engine as it was sold without a turbo. What is ours is called OUR ESTIMATE: always the
        // redline, the limiter and the full build (the rule above or less), and in some lines the revs of a peak or the figures themselves.
        // The table with every source and with what the turbo builds ask of the bottom end: PSXWork/pc153/engines/ENGINES.md.
        const string Ours = ". OUR ESTIMATE: redline, limiter, full build";

        const string Rb26 = "RB26DE, Skyline Autech Version (R32, 1992): 220 PS at 6,800 rpm, 245 Nm at 5,200 rpm: nissan-global.com, heritage collection, 459_skyline_autech_version" +
                            Ours + " (the rule gives 293 PS, a real one with 12:1 pistons made about 240)";
        const string Rotary13B = "13B without a turbo, RX-7 (FC): 146 PS at 6,500 rpm, 187 Nm at 3,500 rpm: en.wikipedia.org, Mazda_Wankel_engine. The FD's 13B-REW was never sold without: the same figures, OUR ESTIMATE for it" + Ours;

        /// <summary>One line, one engine.</summary>
        public static readonly Line[] Lines =
        {
            Sister("nissan", "L4 (DOHC)", 1809),
            Sister("nissan", "L4 (DOHC)", 1998),
            Sister("nissan", "L6 (DOHC)", 2498),
            Sister("toyota", "L4 (DOHC)", 1998),
            Sister("toyota", "L6 (DOHC)", 2997),
            Sister("mitsubishi", "V6 (DOHC)", 2972),
            // the same engines under another name
            Sister("nismo", "L4 (DOHC)", 1998, of: "nissan"),
            Sister("sileighty", "L4 (DOHC)", 1998, of: "nissan"),
            Sister("lexus", "L6 (DOHC)", 2997, of: "toyota"),
            // ---- the factory sold them without a turbo, in a car the catalog does not have ----
            Figures("nissan", "L6 (DOHC)", 2568, hp: 220, hpRpm: 6800, nm: 245, nmRpm: 5200, redline: 7500, limiter: 8000, built: 280, from: Rb26),
            Figures("nismo", "L6 (DOHC)", 2568, hp: 220, hpRpm: 6800, nm: 245, nmRpm: 5200, redline: 7500, limiter: 8000, built: 280, from: Rb26),
            Figures("mazda", "Rotor2 (Rotary)", 654, hp: 146, hpRpm: 6500, nm: 187, nmRpm: 3500, redline: 7000, limiter: 7500, built: 195, from: Rotary13B),
            Figures("mazda", "Rotar2 (Rotary)", 654, hp: 146, hpRpm: 6500, nm: 187, nmRpm: 3500, redline: 7000, limiter: 7500, built: 195, from: Rotary13B),   // (the catalog's spelling)
            Figures("subaru", "Boxer4 (DOHC)", 1994, hp: 150, hpRpm: 6400, nm: 181, nmRpm: 4800, redline: 7000, limiter: 7500, built: 205,
                from: "EJ20, Legacy TS: 150 PS at 6,400 rpm, 181 Nm at 4,800 rpm: legacypic.uk, car/specs.php?id=99" + Ours),
            Figures("subaru", "Boxer4 (DOHC)", 2212, hp: 137, hpRpm: 5800, nm: 190, nmRpm: 4800, redline: 6500, limiter: 7000, built: 185,
                from: "EJ22, one camshaft a side: 137 PS at 5,800 rpm, 190 Nm at 4,800 rpm: en.wikipedia.org, Subaru_EJ_engine" + Ours + " (under the rule's 202 PS, for the plainer heads)"),
            Figures("mitsubishi", "L4 (DOHC)", 1997, hp: 144, hpRpm: 5700, nm: 182, nmRpm: 3500, redline: 6800, limiter: 7200, built: 200, blower: false,
                from: "4G63, Galant 2.0 GTi-16V: 144 PS at 5,700 rpm, 182 Nm at 3,500 rpm: cararac.com (cars-data.com has 170 Nm)" + Ours),
            Figures("mitsubishi", "V6 (DOHC)", 2498, hp: 163, hpRpm: 5750, nm: 223, nmRpm: 4500, redline: 6500, limiter: 7000, built: 215, blower: false,
                from: "6A13, one camshaft a bank: 163 to 175 PS at 5,750 rpm, 223 to 230 Nm at 4,500 rpm, the lower of each: en.wikipedia.org, Mitsubishi_6A1_engine" + Ours + " (under the rule's 232 PS, for the plainer heads)"),
            Figures("mitsubishi", "L4 (SOHC)", 1795, hp: 100, hpRpm: 5500, nm: 142, nmRpm: 3500, redline: 6000, limiter: 6500, built: 140, blower: false,
                from: "4G62 with a carburettor: 85 to 100 hp, 135 to 145 Nm: mymotorlist.com, engines/mitsubishi/4g62. OUR ESTIMATE: the revs of both peaks, redline, limiter, full build"),
            Figures("nissan", "V6 (DOHC)", 2960, hp: 225, hpRpm: 6400, nm: 268, nmRpm: 4800, redline: 7000, limiter: 7200, built: 275, blower: false,
                from: "VG30DE, 300ZX (Z32): 225 PS at 6,400 rpm, 268 Nm at 4,800 rpm: grassrootsmotorsports.com, nissan-300zx-buyers-guide" + Ours),
            Figures("nissan", "V6 (SOHC)", 2960, hp: 162, hpRpm: 5200, nm: 235, nmRpm: 4000, redline: 6000, limiter: 6400, built: 195,
                from: "VG30E, 300ZX (Z31): 160 hp, 235 Nm: en.wikipedia.org, Nissan_VG_engine; 5,200 rpm: xenonzcar.com, z31/engines. OUR ESTIMATE: the revs of the torque, redline, limiter, full build"),
            Figures("nissan", "L6 (DOHC)", 1998, hp: 155, hpRpm: 6400, nm: 184, nmRpm: 5600, redline: 7200, limiter: 7600, built: 210,
                from: "RB20DE: 155 PS at 6,400 rpm, 181 to 186 Nm at 5,600 rpm, the middle: en.wikipedia.org, Nissan_RB_engine" + Ours),
            Figures("nissan", "L4 (DOHC)", 1990, hp: 150, hpRpm: 6000, nm: 181, nmRpm: 4800, redline: 7000, limiter: 7500, built: 205, blower: false,
                from: "FJ20E: 150 PS at 6,000 rpm, 181 Nm at 4,800 rpm: en.wikipedia.org, Nissan_FJ_engine" + Ours),
            Figures("toyota", "L6 (DOHC)", 2491, hp: 170, hpRpm: 6000, nm: 235, nmRpm: 4800, redline: 6500, limiter: 7000, built: 225,
                from: "1JZ-GE up to 1995: 170 PS at 6,000 rpm, 235 Nm at 4,800 rpm: en.wikipedia.org, Toyota_JZ_engine" + Ours),
            Figures("lexus", "L6 (DOHC)", 2491, hp: 200, hpRpm: 6000, nm: 251, nmRpm: 4000, redline: 6500, limiter: 7000, built: 250,
                from: "1JZ-GE from 1995: 200 PS at 6,000 rpm, 251 Nm at 4,000 rpm: en.wikipedia.org, Toyota_JZ_engine" + Ours),
            Figures("toyota", "L6 (DOHC)", 2954, hp: 193, hpRpm: 6000, nm: 250, nmRpm: 3600, redline: 6500, limiter: 7000, built: 235, blower: false,
                from: "7M-GE: 193 to 207 PS at 6,000 rpm, 250 to 265 Nm at 3,600 rpm, the lower of each: en.wikipedia.org, Toyota_M_engine" + Ours),
            Figures("toyota", "L4 (DOHC)", 1331, hp: 89, hpRpm: 6600, nm: 117, nmRpm: 5200, redline: 7000, limiter: 7300, built: 125, blower: false,
                from: "4E-FE: 89 PS at 6,600 rpm, 117 Nm at 5,200 rpm: en.wikipedia.org, Toyota_E_engine" + Ours),
            Figures("honda", "L4 (SOHC)", 1231, hp: 67, hpRpm: 5500, nm: 98, nmRpm: 3500, redline: 6200, limiter: 6500, built: 95, blower: false,
                from: "ER, City R: 67 PS, 98 Nm: ultimatespecs.com, Honda-City-I-R. OUR ESTIMATE: the revs of both peaks, redline, limiter, full build"),
            Figures("bmw", "L4 (SOHC)", 1990, hp: 130, hpRpm: 5800, nm: 177, nmRpm: 4500, redline: 6400, limiter: 6800, built: 185, blower: false,
                from: "M10, 2002 tii: 130 PS at 5,800 rpm, 177 Nm at 4,500 rpm: en.wikipedia.org, BMW_M10" + Ours),
            Figures("audi", "L5 (SOHC)", 2144, hp: 136, hpRpm: 5700, nm: 180, nmRpm: 4800, redline: 6300, limiter: 6700, built: 185, blower: false,
                from: "2.1 five, Audi 100: 136 PS at 5,700 rpm, about 180 Nm: auto-data.net, zeperfs.com. OUR ESTIMATE: the revs of the torque, redline, limiter, full build (under the rule's 205 PS: two valves a cylinder)"),
            Figures("lancia", "L4 (DOHC)", 1995, hp: 146, hpRpm: 6000, nm: 173, nmRpm: 4000, redline: 6800, limiter: 7200, built: 200,
                from: "2.0 twin cam, Thema 16V: 146 hp, 173 Nm at 4,000 rpm: cars-data.com, encycarpedia.com. OUR ESTIMATE: the revs of the power, redline, limiter, full build"),
            Figures("lotus", "L4 (DOHC)", 2174, hp: 162, hpRpm: 6500, nm: 217, nmRpm: 5000, redline: 7000, limiter: 7500, built: 205, blower: false,
                from: "912, Esprit S3: 160 hp at 6,500 rpm, 160 lb-ft at 5,000 rpm: en.wikipedia.org, Lotus_900_series" + Ours),
            Figures("buick", "V6 (OHV)", 3791, hp: 152, hpRpm: 4400, nm: 271, nmRpm: 2200, redline: 5200, limiter: 5600, built: 185,
                from: "3.8 V6: 150 hp at 4,400 rpm, 200 lb-ft at 2,200 rpm: en.wikipedia.org, Buick_V6_engine" + Ours),
            Figures("renault", "L4 (OHV)", 1397, hp: 93, hpRpm: 6400, nm: 115, nmRpm: 4000, redline: 6800, limiter: 7200, built: 120, blower: false,
                from: "1.4, R5 Alpine: 93 PS at 6,400 rpm, about 115 Nm at 4,000 rpm: encycarpedia.com, ultimatespecs.com" + Ours),
            Figures("ruf", "Boxer6 (SOHC)", 3600, hp: 272, hpRpm: 6100, nm: 330, nmRpm: 5000, redline: 6700, limiter: 7000, built: 330,
                from: "3.6 flat six of the 993: 272 PS at 6,100 rpm, 330 Nm at 5,000 rpm: auto-data.net, 911-993-carrera-3.6-272hp" + Ours),
            // ---- the factory sold a near relative without a turbo ----
            Figures("audi", "V6 (DOHC)", 2671, hp: 186, hpRpm: 6000, nm: 270, nmRpm: 3200, redline: 6500, limiter: 6800, built: 225,
                from: "OUR ESTIMATE from the 2.8 of the same family (193 PS at 6,000 rpm, 280 Nm), scaled to 2,671 cc: the engine itself was never sold without a turbo"),
            Figures("nismo", "L6 (DOHC)", 2771, hp: 235, hpRpm: 6800, nm: 264, nmRpm: 5200, redline: 7500, limiter: 8000, built: 300,
                from: "OUR ESTIMATE from the RB26DE (220 PS, 245 Nm), scaled to the 2,771 cc of the 400R"),
            Figures("nismo", "L6 (DOHC)", 0, hp: 220, hpRpm: 6800, nm: 245, nmRpm: 5200, redline: 7500, limiter: 8000, built: 280, from: Rb26),   // (the R-tune: the catalog has no cubic centimetres of it)
            Figures("lotus", "L6 (DOHC)", 3615, hp: 247, hpRpm: 6000, nm: 330, nmRpm: 3600, redline: 6300, limiter: 6800, built: 300, blower: false,
                from: "OUR ESTIMATE from two relatives scaled to 3,615 cc: the 3.0 24V (204 PS at 6,000 rpm, 270 Nm) gives 248 PS, the tuner's 4.0 24V (272 PS, 395 Nm) 247: en.wikipedia.org, Opel_Omega"),
            Figures("ruf", "Boxer6 (SOHC)", 3366, hp: 240, hpRpm: 5900, nm: 300, nmRpm: 4800, redline: 6300, limiter: 6700, built: 290, blower: false,
                from: "OUR ESTIMATE from the 3.2 flat six (231 PS at 5,900 rpm, 284 Nm at 4,800 rpm, generally known, not looked up), scaled to 3,366 cc and rounded down"),
            Figures("ford", "L4 (DOHC)", 1804, hp: 115, hpRpm: 6000, nm: 160, nmRpm: 4000, redline: 7500, limiter: 8000, built: 160, blower: false,
                from: "OUR ESTIMATE from the 1.8 twin cam of the Escort RS1800 (1,835 cc, 115 bhp): the engine itself was never sold without a turbo"),
            Figures("peugeot", "L4 (DOHC)", 1775, hp: 145, hpRpm: 6500, nm: 163, nmRpm: 5000, redline: 7200, limiter: 7600, built: 195, blower: false,
                from: "OUR ESTIMATE from the 405 Mi16 (1,905 cc, 147 to 160 PS at 6,500 rpm, 170 Nm at 5,000 rpm: auto-data.net, cars-data.com), scaled to 1,775 cc"),
            Figures("jaguar", "V6 (DOHC)", 3498, hp: 290, hpRpm: 7000, nm: 350, nmRpm: 5500, redline: 7200, limiter: 7500, built: 350, blower: false,
                from: "OUR ESTIMATE from the rally V6 it was made of (MG Metro 6R4 Clubman, 2,991 cc: 250 bhp at 7,000 rpm, 225 lb-ft at 6,500 rpm: evo.co.uk), scaled to 3,498 cc and rounded down"),
            // ---- nothing was ever sold: the careful side ----
            Figures("lotus", "V8 (DOHC)", 3506, hp: 284, hpRpm: 6800, nm: 315, nmRpm: 5500, redline: 7200, limiter: 7500, built: 345, blower: false,
                from: "918 without a turbo, on the maker's data sheet and in no car we know of: 280 bhp at 6,800 rpm, 232 lb-ft at 5,500 rpm: lotusespritworld.com, V8_Engine_Spec" + Ours),
            Figures("nissan", "V8 (DOHC)", 3495, hp: 220, hpRpm: 6000, nm: 310, nmRpm: 4000, redline: 7000, limiter: 7000, built: 265, blower: false,
                from: "OUR ESTIMATE, no source: a race engine that never ran without its turbos. The maker's 4.5 road V8 (280 PS at 6,000 rpm, 400 Nm at 4,000 rpm: nissan-global.com, infiniti_q45) scaled to 3,495 cc"),
        };

        /// <summary>The sheet of this car with its turbo off, or null: no factory turbo, a car built to race, or no line for its engine.</summary>
        public static CarSpec Of(CarSpec spec)
        {
            if (spec == null || !spec.IsTurbo || spec.IsBuiltToTune || spec.hp <= 0) return null;
            foreach (var l in Lines) if (l.Fits(spec)) return Sheet(spec, l);
            return null;
        }

        /// <summary>This car with that line's engine. Null when the line names a sister and the catalog has none.</summary>
        public static CarSpec Sheet(CarSpec spec, Line l)
        {
            if (spec == null || l == null) return null;
            var c = spec.CopyForEngine();
            c.asp = "NA";
            if (l.sister)
            {
                var s = SisterOf(spec, l);
                if (s == null) return null;
                c.hp = s.hp; c.peakTorqueNm = s.peakTorqueNm; c.tcRPMs = s.tcRPMs; c.tcNorm = s.tcNorm;
                c.idleRPM = s.idleRPM; c.redline = s.redline; c.revLimit = s.revLimit; c.builtHp = s.builtHp;
                // The recording and what is done to it are the engine's, not the body's.
                c.engineFamily = s.engineFamily;
                c.voiceRateMul = s.voiceRateMul; c.voiceLevelMul = s.voiceLevelMul; c.voicePeakHz = s.voicePeakHz; c.voicePeakDb = s.voicePeakDb; c.voiceShelfDb = s.voiceShelfDb;
                c.lopeDepth = s.lopeDepth; c.lopeOrder = s.lopeOrder; c.lopeFadeTop = s.lopeFadeTop; c.lopePhase = s.lopePhase;
            }
            else
            {
                c.hp = l.hp; c.peakTorqueNm = l.nm; c.redline = l.redline; c.revLimit = l.limiter;
                // (the ladder without boost ends at the line's figure. The sheet's own ceiling is what a boost on it may reach, and never less than
                // the compression of the built engine allows)
                c.naFull = l.built;
                c.noBlower = l.noBlower;
                c.builtHp = Mathf.Max(Mathf.RoundToInt(l.hp + (l.built - l.hp) / CarTune.NaPathShare), Mathf.RoundToInt(l.built * CarTune.CompGain(CarTune.HighComp)));
                Curve(l, c.idleRPM, out c.tcRPMs, out c.tcNorm);
            }
            c.topSpeedMps = spec.topSpeedMps * Mathf.Pow(c.hp / (float)spec.hp, 1f / 3f);
            c.Decode();
            return c;
        }

        static CarSpec SisterOf(CarSpec spec, Line l)
        {
            CarSpec best = null;
            foreach (var s in CarCatalog.All)
                if (s.IsNaturallyAspirated && !s.IsBuiltToTune && s.hp > 0 && l.FitsSister(s) &&
                    (best == null || Mathf.Abs(s.modelYear - spec.modelYear) < Mathf.Abs(best.modelYear - spec.modelYear))) best = s;
            return best;
        }

        /// <summary>
        /// A torque curve through the two points a sheet prints, as the catalog writes one: up to the torque peak on a parabola,
        /// from there to the power peak on another, and past it falling fast enough that the power falls too.
        /// </summary>
        static void Curve(Line l, int idle, out string rpms, out string norm)
        {
            float top = Mathf.Max(l.limiter, l.hpRpm), tp = l.hp * CarSpec.PsWatts / (l.hpRpm * Mathf.PI / 30f) / Mathf.Max(1, l.nm);
            var a = new StringBuilder(); var b = new StringBuilder();
            const float Step = 400f;
            for (float r = Mathf.Ceil((idle + 600f) / Step) * Step; r < top + Step - 1f; r += Step)
            {
                float t;
                if (r <= l.nmRpm) { float d = 1f - r / l.nmRpm; t = 1f - 0.5f * d * d; }
                else if (r <= l.hpRpm) { float d = (r - l.nmRpm) / (l.hpRpm - (float)l.nmRpm); t = 1f - (1f - tp) * d * d; }
                else { float d = r - l.hpRpm; t = tp * (1f - d / l.hpRpm - 0.08e-6f * d * d); }
                if (a.Length > 0) { a.Append(';'); b.Append(';'); }
                a.Append(Mathf.RoundToInt(r)); b.Append(Mathf.Max(0.05f, t).ToString("0.0000", CultureInfo.InvariantCulture));
            }
            rpms = a.ToString(); norm = b.ToString();
        }
    }
}
