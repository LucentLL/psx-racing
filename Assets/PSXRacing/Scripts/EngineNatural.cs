using System;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// WHAT A FACTORY TURBO ENGINE IS WITHOUT ITS TURBO (owner, 2026-12-30: "Engine buildings should show multiple paths to
    /// peak power (Natural Aspirated, Turbo, and Supercharged (if possible))"). The catalog knows such an engine with its
    /// boost only. One line of <see cref="Lines"/> per engine says what it makes without: from then on its cars have all three
    /// ways, in the shop, on the road, on the dyno and in the ear. An engine without a line stays NOT OFFERED YET.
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

            public bool Fits(CarSpec s) => Is(s, maker);
            public bool FitsSister(CarSpec s) => sister && Is(s, string.IsNullOrEmpty(sisterMaker) ? maker : sisterMaker);
            bool Is(CarSpec s, string word) => s != null && s.dispCc == cc && s.eType == type && s.id != null && s.id.StartsWith(word + "_", StringComparison.Ordinal);
        }

        public static Line Sister(string maker, string type, int cc, string of = "") => new Line { maker = maker, type = type, cc = cc, sister = true, sisterMaker = of, from = "the catalog's sheet of the same engine without a turbo" };

        public static Line Figures(string maker, string type, int cc, int hp, int hpRpm, int nm, int nmRpm, int redline, int limiter, int built, string from) =>
            new Line { maker = maker, type = type, cc = cc, hp = hp, hpRpm = hpRpm, nm = nm, nmRpm = nmRpm, redline = redline, limiter = limiter, built = built, from = from };

        const string Rb26 = "RB26DE, Skyline Autech Version (R32, 1992): 220 PS at 6,800 rpm, 245 Nm at 5,200 rpm: nissan-global.com, heritage collection, 459_skyline_autech_version. " +
                            "OUR ESTIMATE: redline, limiter and the 300 PS of a full build (14.5 bar at 8,000 rpm would be 310; a real one with 12:1 pistons made about 240)";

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
            Figures("nissan", "L6 (DOHC)", 2568, hp: 220, hpRpm: 6800, nm: 245, nmRpm: 5200, redline: 7500, limiter: 8000, built: 300, from: Rb26),
            Figures("nismo", "L6 (DOHC)", 2568, hp: 220, hpRpm: 6800, nm: 245, nmRpm: 5200, redline: 7500, limiter: 8000, built: 300, from: Rb26),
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
                // (the ladder without boost takes a share of the sheet's ceiling: turned round, so that its fourth stage is the line's figure)
                c.builtHp = Mathf.RoundToInt(l.hp + (l.built - l.hp) / CarTune.NaPathShare);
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
