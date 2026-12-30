using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// R1a "HITS LAND WHERE YOU HIT", part 1 (Fault_System_Design_2026-11-11
    /// §3.1, §2 save rules, the R1a row of §10; OWNER'S ANSWERS 1 and 8).
    ///
    /// WHERE. Every contact is taken into the car's OWN frame (the body box,
    /// CarBody.box): FRONT, REAR, SIDE left/right, the four CORNERS (a patch
    /// within tyre radius + 0.15 m of a wheel hub, in plan - a corner wins over
    /// a panel), UNDER (the car pushed UP from below, outside the tyre patches)
    /// and ROOF (pushed DOWN from above, or a horizontal hit above the
    /// beltline: glass and pillars). The world-up test that throws roof
    /// landings, nose digs and belly strikes away stays only for DamageScore,
    /// so AI retirement and the carHP summary do not move.
    ///
    /// HOW HARD. Delta-V over the crash PULSE: the normal impulse summed over
    /// the first 0.2 s after a collider's Enter, over the car's mass. After
    /// 0.2 s a held contact is a scrape (cosmetic, never adds to delta-V).
    /// Capped at closing speed x m_other / (m_car + m_other) x 1.2 (traffic
    /// cars at 1,400 kg, a wall infinite). Barrier sections within 4 m and
    /// 0.6 s of each other are ONE incident, whose delta-V is its hardest
    /// pulse. Trees and poles count a band higher, a glancing hit (under 30
    /// degrees) a band lower (at the bottom band: a scuff and no more).
    ///
    /// WHAT IT BREAKS. The zone tables (REALISTIC; cumulative - a hit rolls its
    /// band and every band below it, each row on its own die, re-read against
    /// the same dice as the pulse grows, so an incident only ever adds). Part 1
    /// writes the starred hit rows panel_damage, bumper_bar, lamp_out and
    /// radiator_leak plus exhaust_damage and roof_glass; a corner's toe / tie
    /// rod / arm column is the existing alignment row (R0a's degrees) until
    /// R1b's per-wheel corners; scuffs and dents move the paint and body lanes
    /// as R0a's did (value code reads them). Rows of later rounds (SRS, oil
    /// pan, frame, fan, condenser, mounts) are not rolled.
    ///
    /// LIVE. The radiator weeps at once through EngineTemp.radiatorCond /
    /// radiatorWeep (0.5 / 2 / 6 % a minute by stage), the pull through
    /// CarController.hitSteerPull, a struck exhaust takes its power at once.
    /// Banked AT THE EVENT: each incident writes the small per-car damage file
    /// (LifeSim.DamageBank, debounced 2 s), folded into the career exactly once
    /// by hitId at every exit stamp, at QUIT / the tow, at the apply-back and at
    /// the next Load. ROLL, DROP and WATER are incidents too (no respawn any
    /// more in a career: they are banked when they happen, not before a reset).
    ///
    /// PSX_FAULT_LOCATED=0 = R0a's stop-gap table at the hit (the base's
    /// behaviour); PSX_FAULT_CRASH=0 = the crash from before R0a (both off).
    /// </summary>
    public static class DamageModel
    {
        public static bool On = System.Environment.GetEnvironmentVariable("PSX_FAULT_LOCATED") != "0";
        /// <summary>R1c-A, PSX_FAULT_GLASS=0: a ROOF hit on an upright car rolls the glass from 1.5 m/s at the flat price (part 2b).</summary>
        public static bool GlassRuleOn = System.Environment.GetEnvironmentVariable("PSX_FAULT_GLASS") != "0";
        /// <summary>The located model runs: its own switch and R0a's (CRASH=0
        /// is the crash from before R0a, which owns the apply-back then).</summary>
        public static bool Live => On && CrashStopGap.On;

        /// <summary>A race harness's census: every responder runs a ledger that
        /// resolves and reports its incidents but banks nothing.</summary>
        public static bool CensusAll;
        public static event System.Action<CollisionResponder, Incident> IncidentReported;
        internal static void Report(CollisionResponder r, Incident i) => IncidentReported?.Invoke(r, i);

        // ---- zones (FaultCause codes: 1 front 2 rear 3 side 4 under; + roof, corner)
        public const int ZNone = 0, ZFront = 1, ZRear = 2, ZSide = 3, ZUnder = 4, ZRoof = 5, ZCorner = 6;
        public static string ZoneName(int z) =>
            z == ZFront ? "front" : z == ZRear ? "rear" : z == ZSide ? "side" : z == ZUnder ? "under" :
            z == ZRoof ? "roof" : z == ZCorner ? "corner" : "none";
        public static readonly string[] CornerNames = { "FL", "FR", "RL", "RR" };

        // ---- incident kinds
        public const int KHit = 0, KBottom = 1, KRoll = 2, KDrop = 3, KWater = 4;
        /// <summary>Damage round 2: a wheel's side on a curb or a wall (WheelScuff; its stage is its band).</summary>
        public const int KWheel = 5;
        public static string KindName(int k) =>
            k == KBottom ? "bump stop" : k == KRoll ? "roll" : k == KDrop ? "drop" : k == KWater ? "water" : k == KWheel ? "wheel" : "hit";

        // ---- the pulse
        public const float PulseSeconds = 0.2f, MergeSeconds = 0.6f, MergeMetres = 4f;
        public const float TrafficKg = 1400f, CapFactor = 1.2f;
        /// <summary>A crushed bumper bar: the next hit in its zone counts x1.3.</summary>
        public const float BarCrushMult = 1.3f;
        public const float CornerPad = 0.15f, VerticalDot = 0.7f, GlancingIncidence = 0.5f;
        /// <summary>The beltline when a shell has no measured cowl: this share
        /// of the box's half-height above its centre.</summary>
        public const float BeltFrac = 0.35f;

        // ---- rolls, drops, water
        /// <summary>A fall shorter than this is a crest jump, not a DROP.</summary>
        public const float DropMinM = 1.5f;
        /// <summary>What springs and stops take before the floor pan meets the
        /// ground: a DROP's UNDER row is read at landing speed less this.</summary>
        public const float SuspensionAbsorbMps = 3f;
        public const float SeaDepthM = 0.5f;

        // ---- the rows part 1 writes
        public const string PanelId = "panel_damage", BarId = "bumper_bar", LampId = "lamp_out",
                            RadiatorId = "radiator_leak", ExhaustId = "exhaust_damage", GlassId = "roof_glass";
        public static readonly string[] RowIds = { PanelId, BarId, LampId, RadiatorId, ExhaustId, GlassId };
        /// <summary>Coolant lost, % a minute above ~90 C, by radiator_leak stage.</summary>
        public static readonly float[] LeakPctMin = { 0f, 0.5f, 2f, 6f };
        public static float LeakFor(float stage) => LeakPctMin[Mathf.Clamp(Mathf.RoundToInt(stage), 0, 3)];
        /// <summary>A leak rate as EngineTemp.radiatorWeep (R0a's 0-1 weep).</summary>
        public static float WeepFor(float pctPerMin) =>
            pctPerMin <= 0f ? 0f : Mathf.Clamp01(pctPerMin / (CrashStopGap.WeepPctPerSec * 60f));
        /// <summary>A struck exhaust's power (design: x0.96-0.98).</summary>
        public const float ExhaustPower = 0.97f;

        // =================== the shell ===================
        /// <summary>The car's geometry in its body box's frame, relative to the
        /// box centre: half extents, hubs (FL FR RL RR), tyre radius, beltline.</summary>
        public sealed class Shell
        {
            public Vector3 half = new Vector3(0.86f, 0.5f, 2.05f);
            public readonly Vector3[] hubs = new Vector3[4];
            public float tyreR = 0.31f, beltY = 0.175f;

            /// <summary>From a model def alone (the self-test's 52 shells).</summary>
            public static Shell FromDef(CarModelDef def)
            {
                var sh = new Shell();
                if (def == null) return sh;
                Vector3 c = def.colliderCenter;
                sh.half = def.colliderSize * 0.5f;
                float tf = def.trackWidth * 0.5f;
                float tr = (def.trackRear > 0f ? def.trackRear : def.trackWidth) * 0.5f;
                float rf = def.wheelRadius, rr = def.tyreRadiusRear > 0f ? def.tyreRadiusRear : def.wheelRadius;
                float wb = def.wheelbase * 0.5f;
                sh.hubs[0] = new Vector3(-tf, rf, wb) - c;
                sh.hubs[1] = new Vector3(tf, rf, wb) - c;
                sh.hubs[2] = new Vector3(-tr, rr, -wb) - c;
                sh.hubs[3] = new Vector3(tr, rr, -wb) - c;
                sh.tyreR = rf;
                sh.beltY = BeltOf(def, sh.half.y);
                return sh;
            }
        }

        /// <summary>The beltline above the box centre: the shell's measured cowl
        /// (the foot of the windscreen), else <see cref="BeltFrac"/> of the half-height.</summary>
        public static float BeltOf(CarModelDef def, float halfY)
        {
            float belt = def != null && def.cowlY > 0f ? def.cowlY - def.colliderCenter.y : halfY * BeltFrac;
            return Mathf.Clamp(belt, 0.1f * halfY, 0.8f * halfY);
        }

        static float Plan(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x, dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        /// <summary>
        /// WHERE a contact patch is. <paramref name="p"/>: the patch centre in
        /// the box frame relative to its centre; <paramref name="n"/>: the push
        /// on the car in the same frame (unit). False = a tyre's patch with the
        /// car upright (the suspension's and the bump stops', not the ledger's).
        /// </summary>
        public static bool Classify(Shell sh, Vector3 p, Vector3 n, bool upright, out int zone, out int side, out int corner,
                                    float minY = float.NaN, float worldNy = float.NaN)
        {
            zone = ZNone; corner = -1;
            float nx = sh.half.x > 1e-3f ? p.x / sh.half.x : 0f;
            side = Mathf.Abs(nx) < CrashStopGap.CentreBand ? 0 : (nx < 0f ? -1 : 1);
            if (n.y > VerticalDot)
            {
                if (upright)
                    for (int i = 0; i < 4; i++)
                        if (Plan(p, sh.hubs[i]) <= sh.tyreR + CornerPad) return false;
                zone = ZUnder;
                return true;
            }
            // R1a part 2 (DamageRules.BodyFirst): on an upright car a push from the side
            // or an end meets the body under the belt first - a wall above a low car's
            // beltline is still a front, rear or side hit; only a patch wholly above the
            // belt (an overhang: a truck bed, a barrier top) is the glass. minY = the
            // patch's lowest point (NaN: the centre's, as part 1 read it).
            // R1c-A (DamageRules.SideHighOn): on an upright car only a push from above (car frame
            // and world) is the roof; any other push meets the body's side or end at any height.
            bool fromAbove = n.y < -VerticalDot &&
                             !(DamageRules.SideHighOn && upright && !float.IsNaN(worldNy) && worldNy > DamageRules.FromAboveWorldY);
            bool high = p.y > sh.beltY &&
                        !(upright && !fromAbove && (DamageRules.SideHighOn || DamageRules.BodyFirst(sh, float.IsNaN(minY) ? p.y : minY)));
            if (fromAbove || high) { zone = ZRoof; return true; }
            for (int i = 0; i < 4; i++)
                if (Plan(p, sh.hubs[i]) <= sh.tyreR + CornerPad && p.y <= sh.hubs[i].y + sh.tyreR + CornerPad)
                {
                    zone = ZCorner; corner = i; side = i % 2 == 0 ? -1 : 1;
                    return true;
                }
            CrashStopGap.Classify(p, sh.half, out zone, out side);
            return true;
        }

        /// <summary>A tree trunk or a pole: static, tall and narrow.</summary>
        public static bool IsNarrow(Collider col)
        {
            if (col == null || col.attachedRigidbody != null) return false;
            if (col is CapsuleCollider cap) return cap.radius * Mathf.Max(col.transform.lossyScale.x, col.transform.lossyScale.z) < 0.6f;
            var b = col.bounds;
            return b.size.y > 1.5f && b.size.x < 1.2f && b.size.z < 1.2f;
        }

        // =================== the bands ===================
        /// <summary>The table band a delta-V reads as in a zone. 0 = nothing.
        /// Front/rear from the bumper's rating; side, corner and roof from 1.5;
        /// under from 1 (1-2 is sparks only).</summary>
        public static int Band(int zone, float dv, CrashStopGap.Bumper bumper, bool narrow, bool glancing, bool barCrushed)
        {
            float v = dv * (barCrushed && (zone == ZFront || zone == ZRear) ? BarCrushMult : 1f);
            int b, max;
            if (zone == ZFront || zone == ZRear)
            {
                b = v < CrashStopGap.RatingMps(bumper) ? 0 : v < 3f ? 1 : v < 5f ? 2 : v < 8f ? 3 : v < 10f ? 4 : 5;
                max = 5;
            }
            else if (zone == ZUnder) { b = v < 1f ? 0 : v < 2f ? 1 : v < 3.5f ? 2 : 3; max = 3; }
            else if (zone == ZRoof) { b = v < 1.5f ? 0 : v < 3f ? 1 : v < 5f ? 2 : 3; max = 3; }
            else { b = v < 1.5f ? 0 : v < 3f ? 1 : v < 5f ? 2 : v < 8f ? 3 : 4; max = 4; }
            if (b > 0 && narrow) b++;
            if (b > 1 && glancing && zone != ZUnder && zone != ZRoof) b--;
            return Mathf.Clamp(b, 0, max);
        }

        /// <summary>A bump-stop strike as a CORNER column: 6 / 8 / 10 m/s.</summary>
        public static int BottomBand(float mps) => mps < 6f ? 0 : mps < 8f ? 1 : mps < 10f ? 2 : 3;

        /// <summary>A DROP's UNDER band from its landing speed (the floor pan
        /// meets the ground at landing less the suspension's share; over 8 m/s
        /// the frame check).</summary>
        public static int DropBand(float landing)
        {
            float v = landing - SuspensionAbsorbMps;
            int b = v < 1f ? 0 : v < 2f ? 1 : v < 3.5f ? 2 : 3;
            return landing > 8f ? 4 : b;
        }

        /// <summary>A ROLL's ROOF band: its hardest roof pulse, and at least the
        /// first band once it went over onto the roof (two quarter-turns).</summary>
        public static int RollBand(float roofDv, int quarters)
        {
            int b = Band(ZRoof, roofDv, CrashStopGap.Bumper.Plastic, false, false, false);
            if (quarters >= 2) b = Mathf.Max(b, 1);
            return b;
        }

        // =================== resolve: the tables ===================
        public const int Dice = 12;
        // die index per row: the same row always reads the same die
        const int DPaint = 0, DCover = 1, DBar = 2, DLamp = 3, DHood = 4, DRad = 5, DExh = 6, DAlign = 7,
                  DBody = 8, DGlass = 9, DMag = 10, DWater = 11;

        public static float[] Draw(System.Random r)
        {
            var d = new float[Dice];
            for (int i = 0; i < Dice; i++) d[i] = (float)r.NextDouble();
            return d;
        }

        static void Scuff(Outcome o, float[] d) => o.paintLoss = Mathf.Max(o.paintLoss, Mathf.Lerp(2f, 5f, d[DPaint]));
        static void Body(Outcome o, float a, float b, float[] d) => o.bodyLoss = Mathf.Max(o.bodyLoss, Mathf.Lerp(a, b, d[DBody]));

        static void AddRow(Outcome o, string id, int stage, float mag, int zone, int side, int corner)
        {
            for (int i = 0; i < o.rows.Count; i++)
                if (o.rows[i].id == id && o.rows[i].zone == zone && o.rows[i].side == side)
                {
                    if (stage > o.rows[i].stage) o.rows[i] = new Row { id = id, stage = stage, mag = mag, zone = zone, side = side, corner = corner };
                    return;
                }
            o.rows.Add(new Row { id = id, stage = stage, mag = mag, zone = zone, side = side, corner = corner });
        }

        static void Radiator(Outcome o, int stage, float[] d)
        {
            for (int i = 0; i < o.rows.Count; i++) if (o.rows[i].id == RadiatorId && o.rows[i].stage >= stage) return;
            AddRow(o, RadiatorId, stage, LeakPctMin[stage], ZFront, 0, -1);
            o.leakPctMin = LeakPctMin[stage];
            float lo = stage == 1 ? 10f : stage == 2 ? 25f : 45f, hi = stage == 1 ? 20f : stage == 2 ? 45f : 60f;
            o.radiatorLoss = Mathf.Lerp(lo, hi, d[DMag]);
        }

        /// <summary>R1a part 2 (DamageRules.CrushOn): from the rails band (8 m/s)
        /// everything ahead of the rails in the crush order is gone whatever
        /// the dice said - cover and hood crushed, the bar pushed back, the
        /// lamps on the struck side (both, square on); from 10 m/s the bar is
        /// torn away and the core crushed.</summary>
        static void Crush(Outcome o, int z, int s, bool front, int b, CrashStopGap.Bumper bumper, float[] d)
        {
            AddRow(o, PanelId, 3, Mathf.Lerp(6f, 8f, d[DMag]), z, s, -1);
            if (bumper != CrashStopGap.Bumper.Chrome) AddRow(o, BarId, b >= 5 ? 3 : 2, BarCrushMult, z, 0, -1);
            if (s != 0) AddRow(o, LampId, 1, 0f, z, s, -1);
            else { AddRow(o, LampId, 1, 0f, z, -1, -1); AddRow(o, LampId, 1, 0f, z, 1, -1); }
            if (front && b >= 5) Radiator(o, 3, d);
        }

        static void Align(Outcome o, int side, int severity)
        {
            if (!CrashStopGap.NewAlignWins(o.alignSeverity, severity)) return;
            o.alignSeverity = severity;
            o.alignSide = side < 0 ? -1 : 1;
        }

        /// <summary>
        /// THE TABLES, pure: the same incident (kind, zone, side, corner, band,
        /// bumper, glancing) and dice give the same outcome, and for one set of
        /// dice a higher band never gives less. Written onto inc.outcome.
        /// </summary>
        public static void Resolve(Incident inc, CrashStopGap.Bumper bumper)
        {
            Tables(inc, bumper);
            if (DamageLedger.OnceOn && inc.kind == KHit) inc.outcome.bodyLoss *= OverTop(inc.zone, inc.band, inc.dv);
        }

        /// <summary>12-26 (a hit counts once): a table ends at its top band, 22 mph for a nose and 18 for a side, and only the drive's
        /// score, which came on top of it, told 30 mph from 60. So the body's loss goes on above that edge by the speed: half as much
        /// again 38 mph over it, and no further.</summary>
        public static float OverTop(int zone, int band, float dv)
        {
            bool end = zone == ZFront || zone == ZRear;
            if (!end && zone != ZSide && zone != ZCorner || band < (end ? 5 : 4)) return 1f;
            return 1f + 0.5f * Mathf.Clamp01((dv - (end ? 10f : 8f)) / 17f);
        }

        static void Tables(Incident inc, CrashStopGap.Bumper bumper)
        {
            var o = inc.outcome;
            o.Clear();
            var d = inc.draws ?? new float[Dice];
            int b = inc.band, z = inc.zone, s = inc.side;
            if (inc.kind == KWheel)
            {
                // damage round 2: that wheel's rash at the stage the strike read (WheelScuff.StageFor)
                int st = Mathf.Clamp(b, 0, 3);
                if (st > 0 && inc.corner >= 0 && inc.corner < 4)
                {
                    AddRow(o, WheelScuff.IdFor(inc.corner), st, WheelScuff.ValuePct[st], ZCorner, s, inc.corner);
                    o.paintLoss = WheelScuff.PaintLoss[st];
                }
                return;
            }
            if (inc.kind == KWater)
            {
                o.flood = true;
                o.hydrolock = inc.running && d[DWater] < 0.5f;
                return;
            }
            if (b <= 0) return;
            // DAMAGE-1224 (LAB "crashbody"; never set while it is off): a scrape is a light panel row, so it has a price and a repair
            if (inc.rubbed && z != ZUnder && z != ZRoof)
                AddRow(o, PanelId, 1, Mathf.Lerp(1f, 2f, d[DMag]), z, z == ZCorner && inc.corner >= 0 ? (inc.corner % 2 == 0 ? -1 : 1) : s, z == ZCorner ? inc.corner : -1);
            switch (z)
            {
                case ZFront:
                case ZRear:
                {
                    bool front = z == ZFront;
                    Scuff(o, d);
                    if (b == 1 && inc.glancing) return;          // a glancing rub: a scuff and no more
                    float panelMag = Mathf.Lerp(1f, 2f, d[DMag]);
                    if (bumper == CrashStopGap.Bumper.Chrome)
                    {
                        // chrome dents from 1.5 m/s but shields the body to 3
                        if (d[DCover] < 0.30f) AddRow(o, PanelId, 1, panelMag, z, s, -1);
                    }
                    else
                    {
                        if (d[DCover] < 0.30f) AddRow(o, PanelId, 1, panelMag, z, s, -1);    // cover cracked
                        if (d[DBar] < 0.25f) AddRow(o, BarId, 1, BarCrushMult, z, 0, -1);      // bar crushed (hidden)
                    }
                    if (b < 2) return;
                    if (d[DCover] < 0.80f || d[DHood] < 0.30f)                                  // cover; hood / latch / fender
                        AddRow(o, PanelId, 2, Mathf.Lerp(3f, 5f, d[DMag]), z, s, -1);
                    if (bumper != CrashStopGap.Bumper.Chrome && d[DBar] < 0.60f) AddRow(o, BarId, 1, BarCrushMult, z, 0, -1);
                    // (DAMAGE-1224, LAB "crashbody": from about 30 mph a tail loses one for certain)
                    if (d[DLamp] < (front ? 0.40f : 0.50f) || !front && b >= 3 && CrashShape.On)                                    // head lamp / pop-up, or a tail lamp
                    {
                        int ls = s != 0 ? s : (d[DLamp] < (front ? 0.20f : 0.25f) ? -1 : 1);
                        AddRow(o, LampId, 1, 0f, z, ls, -1);
                    }
                    if (front && d[DRad] < 0.15f) Radiator(o, 1, d);                           // radiator weep
                    if (!front && d[DExh] < 0.30f) AddRow(o, ExhaustId, 1, 2f, z, 0, -1);      // exhaust tip
                    Body(o, 3f, 8f, d);
                    if (b < 3) return;
                    if (d[DCover] < 0.80f) AddRow(o, PanelId, 3, Mathf.Lerp(6f, 8f, d[DMag]), z, s, -1);
                    if (front && d[DRad] < 0.60f) Radiator(o, 2, d);                           // radiator holed
                    if (DamageRules.CrushOn && bumper != CrashStopGap.Bumper.Chrome && d[DBar] < 0.60f)
                        AddRow(o, BarId, 2, BarCrushMult, z, 0, -1);                           // bar pushed back (R1a part 2)
                    Body(o, 8f, 15f, d);
                    if (b < 4) return;
                    if (front && d[DRad] < 0.90f) Radiator(o, 3, d);                           // radiator crushed
                    if (DamageRules.CrushOn) Crush(o, z, s, front, b, bumper, d);              // R1a part 2: the crush order
                    Body(o, 15f, 25f, d);
                    if (b < 5) return;
                    Body(o, 25f, 40f, d);                                                      // rails, core support: R1b
                    return;
                }
                case ZSide:
                    Scuff(o, d);                                                               // scuff, crease
                    if (b < 2) return;
                    if (d[DCover] < 0.60f) AddRow(o, PanelId, 2, Mathf.Lerp(3f, 5f, d[DMag]), z, s, -1);   // door dent
                    Body(o, 3f, 8f, d);
                    if (b < 3) return;
                    if (d[DCover] < 0.80f) AddRow(o, PanelId, 3, Mathf.Lerp(6f, 8f, d[DMag]), z, s, -1);   // jammed door, rocker
                    Body(o, 10f, 20f, d);
                    if (b < 4) return;
                    Body(o, 20f, 35f, d);                                                      // floor or pillar
                    return;
                case ZCorner:
                {
                    if (inc.kind != KBottom) Scuff(o, d);
                    int cs = inc.corner >= 0 ? (inc.corner % 2 == 0 ? -1 : 1) : (s != 0 ? s : 1);
                    if (d[DAlign] < 0.25f) Align(o, cs, 1);                                     // toe 0.02-0.08 deg
                    // DAMAGE-1219 (DamageSides): the wing over that wheel and the wheel's rim show it
                    bool shows = DamageSides.On && inc.kind == KHit && inc.corner >= 0 && inc.corner < 4;
                    if (shows && WheelScuff.On) AddRow(o, WheelScuff.IdFor(inc.corner), Mathf.Clamp(b, 1, 3),
                                                       WheelScuff.ValuePct[Mathf.Clamp(b, 1, 3)], ZCorner, cs, inc.corner);
                    if (shows && b >= 2 && d[DCover] < 0.80f)
                        AddRow(o, PanelId, b >= 3 ? 3 : 2, Mathf.Lerp(b >= 3 ? 6f : 3f, b >= 3 ? 8f : 5f, d[DMag]), ZCorner, cs, inc.corner);
                    if (b < 2) return;
                    if (d[DAlign] < 0.40f) Align(o, cs, 2);                                     // tie rod bent
                    if (b < 3) return;
                    if (d[DAlign] < 0.50f) Align(o, cs, 2);                                     // arm, strut or knuckle
                    if (b < 4) return;
                    Align(o, cs, 2);                                                           // subframe / knuckle: R1b, FAIL part 2
                    Body(o, 5f, 15f, d);
                    return;
                }
                case ZUnder:
                    if (b < 2) { o.sparks = true; return; }                                    // sparks only
                    if (d[DExh] < 0.65f) AddRow(o, ExhaustId, 1, 2f, z, 0, -1);                // exhaust, hanger, heat shield
                    if (b < 3) return;
                    if (d[DExh] < 0.65f) AddRow(o, ExhaustId, 2, 4f, z, 0, -1);
                    Body(o, 2f, 6f, d);                                                        // floor dents (pan, lines: R2a+)
                    if (b < 4) return;
                    Body(o, 15f, 30f, d);                                                      // the DROP's frame check: R1b
                    return;
                case ZRoof:
                {
                    Scuff(o, d);                                                               // roof scuffed
                    // R1c-A (PSX_FAULT_GLASS): a brush of the glass or a pillar on an upright car
                    // (a hit, not a roll) reads one band softer: under 3 m/s a scuff, never a crushed roof
                    int g = inc.kind == KHit && GlassRuleOn ? Mathf.Min(b - 1, 2) : b;
                    if (g < 1) return;
                    // DAMAGE-1219 (DamageSides): the glass breaks on the side it was struck (a roll: 0, all round)
                    int gs = DamageSides.On && inc.kind == KHit ? s : 0;
                    if (d[DGlass] < 0.30f) AddRow(o, GlassId, 1, 3f, z, gs, -1);              // glass cracked
                    if (g < 2) return;
                    AddRow(o, GlassId, 2, 15f, z, gs, -1);                                     // roof dented, windshield
                    Body(o, 5f, 15f, d);
                    if (g < 3) return;
                    AddRow(o, GlassId, 3, 40f, z, gs, -1);                                     // roof crushed (FAIL: part 2)
                    Body(o, 25f, 40f, d);
                    return;
                }
            }
        }
    }

    /// <summary>One row an outcome writes (DamageModel.RowIds).</summary>
    public struct Row
    {
        public string id;
        public int stage;
        /// <summary>The row's size: value % (panels, glass), %/min (radiator),
        /// power % (exhaust), the x1.3 (bar).</summary>
        public float mag;
        public int zone, side, corner;
        /// <summary>VisualOnly: how far the bumper bar behind this cover went (1 crushed, 2 pushed back, 3 torn away), for its picture.</summary>
        public int bar;
    }

    /// <summary>What one incident does to the car.</summary>
    public sealed class Outcome
    {
        public float paintLoss, bodyLoss, radiatorLoss, leakPctMin;
        public int alignSide, alignSeverity;
        public bool flood, hydrolock, sparks;
        public readonly List<Row> rows = new List<Row>();

        public void Clear()
        {
            paintLoss = bodyLoss = radiatorLoss = leakPctMin = 0f;
            alignSide = alignSeverity = 0;
            flood = hydrolock = sparks = false;
            rows.Clear();
        }

        /// <summary>Anything at all (sparks are not damage).</summary>
        public bool Any => paintLoss > 0f || bodyLoss > 0f || radiatorLoss > 0f || alignSeverity > 0 ||
                           flood || hydrolock || rows.Count > 0;
        /// <summary>A cosmetic mark and nothing else.</summary>
        public bool ScuffOnly => paintLoss > 0f && bodyLoss <= 0f && radiatorLoss <= 0f && alignSeverity == 0 &&
                                 !flood && !hydrolock && rows.Count == 0;

        public bool HasRow(string id) { foreach (var r in rows) if (r.id == id) return true; return false; }

        public override string ToString()
        {
            if (!Any) return sparks ? "sparks" : "nothing";
            var sb = new System.Text.StringBuilder();
            if (paintLoss > 0f) sb.Append("paint -").Append(paintLoss.ToString("0.0")).Append(' ');
            if (bodyLoss > 0f) sb.Append("body -").Append(bodyLoss.ToString("0.0")).Append(' ');
            foreach (var r in rows) sb.Append(r.id).Append(" s").Append(r.stage).Append(' ');
            if (radiatorLoss > 0f) sb.Append("radiator -").Append(radiatorLoss.ToString("0")).Append(' ');
            if (alignSeverity > 0) sb.Append("align ").Append(alignSeverity >= 2 ? "severe " : "minor ")
                                     .Append(alignSide < 0 ? "left " : "right ");
            if (flood) sb.Append("flood ");
            if (hydrolock) sb.Append("hydrolock ");
            return sb.ToString().TrimEnd();
        }
    }

    /// <summary>One crash, strike, roll, drop or dunking: a hitId, where, how
    /// hard (its hardest pulse), its dice and what it did.</summary>
    public sealed class Incident
    {
        public int hitId, kind, zone, side, corner = -1, band;
        public float dv, closing, t0, tLast;
        /// <summary>12-25 (DamageRules.RealStopOn): the most speed the car lost within 0.3 s while this hit was on, every push counted (CarHits); -1: not measured.</summary>
        public float lost = -1f;
        /// <summary>A bar crushed by an earlier hit stood behind it (its band was read with BarCrushMult).</summary>
        public bool barGone;
        public Vector3 pos;
        public bool narrow, glancing, running, reported;
        public string what = "";
        public float[] draws;
        public readonly Outcome outcome = new Outcome();
        public int quarters;
        /// <summary>R1a part 2a: how square on from the front its push was (SrsBag.FrontCos; 0 unknown).</summary>
        public float frontCos;
        /// <summary>R1a part 2: the structural FAIL this incident is (DamageRules), 0 none.</summary>
        public int fail;
        /// <summary>R1c-A: the driver's injury from this incident (LifeSim.CrashFates), 0 none, and its score.</summary>
        public int injury;
        public float injScore;
        /// <summary>Fix pass 1 (the race census): another car's nose struck this
        /// one, and this car's nose did not strike it - not this driver's doing.</summary>
        public bool struck;
        /// <summary>VisualOnly: it was booked for its look alone.</summary>
        public bool look;
        /// <summary>DAMAGE-1224 (CrashShape, LAB "crashbody"): the shape of its blows on the body; null while the row is off.</summary>
        public List<Dent> dents;
        /// <summary>DAMAGE-1224 (the same row): its metal was dragged along something, long and hard enough to have to be put right.</summary>
        public bool rubbed;
        /// <summary>12-26: what the contacts of this hit put into the drive's damage score (DamageLedger.Carried).</summary>
        public float knock;
    }

    /// <summary>
    /// One drive's damage on one car (the career car: Banks; or a census
    /// car: resolves and reports, writes nothing). Fed by CollisionResponder.
    /// </summary>
    public sealed partial class DamageLedger : ICrashBook
    {
        readonly CarController car;
        readonly CollisionResponder resp;
        readonly EngineTemp temp;
        readonly Rigidbody rb;
        readonly CarBody body;
        readonly System.Random rng;
        public readonly bool Banks;
        /// <summary>The arcade's FULL damage (ArcadeDamage): what happens to the
        /// car happens on this drive - the pull, the power, the radiator, the
        /// bags, the FAIL - without banking (no save, no injury).</summary>
        public bool LiveFx;
        /// <summary>DAMAGE: VISUAL ONLY (VisualOnly): a hit leaves what can be seen and nothing else. The arcade's: as the race
        /// was armed. The career's: the switch as it stands NOW (owner, 2026-12-26: "I still can't enable "visual only" car
        /// damage so I can test out crashing damage visuals"): turned in the middle of a drive it holds from the next contact
        /// on; what a hit did before stays as it is. Every hit remembers which of the two it was (<see cref="Incident.look"/>).</summary>
        public bool LookOnly
        {
            get
            {
                if (Banks)
                {
                    bool now = VisualOnly.In(LifeSim.LifeSimManager.State);
                    if (now != lookOnly) { lookOnly = now; Switched(); }
                }
                return lookOnly;
            }
            set => lookOnly = value;
        }
        bool lookOnly;

        /// <summary>The switch was turned in the middle of a drive: no hit goes on across it. A contact that is on ends here for
        /// the book, the next one opens a hit of the new kind; a bar that only LOOKS crushed does not make a real hit worse.</summary>
        void Switched()
        {
            Debug.Log("[Damage] from now on: " + (lookOnly ? "VISUAL ONLY" : "FULL"));
            pulses.Clear();
            dropInc = null;
            for (int z = 0; z < barCrushed.Length; z++) { barCrushed[z] = false; barFrom[z] = 0; }
            var s = LifeSim.LifeSimManager.State;
            CarriedBars(s != null ? s.FindCar(CarId) : null);
            foreach (var inc in incidents) BarsOf(inc);
        }

        /// <summary>The crushed bars and the leaking core the car came out with.</summary>
        void CarriedBars(LifeSim.OwnedCar owned)
        {
            if (owned == null || owned.faults == null) return;
            foreach (var f in owned.faults)
            {
                if (f == null) continue;
                bool end = (f.zone1 == DamageModel.ZFront || f.zone1 == DamageModel.ZRear) && !f.patched;   // (life148: refitted for this race)
                if (end && (f.id == DamageModel.BarId || lookOnly && f.bar > 0)) barCrushed[f.zone1] = true;      // (VISUAL ONLY: its dents go as deep as they would)
                if (f.id == DamageModel.RadiatorId) baseWeep = Mathf.Max(baseWeep, DamageModel.WeepFor(DamageModel.LeakFor(f.stage)));
            }
        }

        void BarsOf(Incident inc)
        {
            foreach (var r in inc.outcome.rows)
                if ((r.id == DamageModel.BarId || lookOnly && r.bar > 0) && (r.zone == DamageModel.ZFront || r.zone == DamageModel.ZRear) && !barCrushed[r.zone])
                {
                    barCrushed[r.zone] = true;
                    barFrom[r.zone] = inc.hitId;
                }
        }
        /// <summary>The drive's damage acts on the car: a career car's, or the
        /// arcade's FULL.</summary>
        public bool Acts => (Banks || LiveFx) && !LookOnly;
        public string CarId = "";
        public int Day;
        public float Odo;
        public string DriveTag = "";
        public CrashStopGap.Bumper bumper;
        /// <summary>Tests force the dice through this.</summary>
        public System.Func<float[]> DrawOverride;
        /// <summary>Front and rear (index = zone) carry a crushed bar.</summary>
        public readonly bool[] barCrushed = new bool[3];
        /// <summary>The leak the car came out with (its radiator_leak row).</summary>
        public float baseWeep;
        public readonly List<Incident> incidents = new List<Incident>();
        /// <summary>R1a part 2: the drive's structural FAIL (DamageRules.Fail*), 0 = none, and its hit.</summary>
        public int Failed, FailHitId;

        float radiatorApplied;
        bool exhaustApplied, dirty;
        float lastWrite = -100f;

        sealed class Pulse
        {
            public int colliderId;
            public float t0, jn, closing, ratio;
            public Vector3 normal;
            public Incident inc, inc2;   // inc2: the panel under the glass (DamageRules.SpanZone)
            public float tSeen;
            public bool roll;
            public CrashShape.Blow blow;         // DAMAGE-1224: this pulse's dent (off: none)
            public bool narrow, glancing;
            public bool rub; public int zone, side, corner; public float frontCos;      // 12-26: joined a running scrape on another part of the same flank; what it would be by itself
        }
        readonly List<Pulse> pulses = new List<Pulse>();
        readonly DamageModel.Shell shell = new DamageModel.Shell();
        static Vector3[] pts = new Vector3[16];

        public DamageLedger(CarController car, CollisionResponder resp, bool banks, int seed)
        {
            this.car = car;
            this.resp = resp;
            Banks = banks;
            temp = car != null ? car.GetComponent<EngineTemp>() : null;
            rb = car != null ? car.GetComponent<Rigidbody>() : null;
            body = car != null ? car.GetComponent<CarBody>() : null;
            rng = new System.Random(seed);
            DriveTag = ((uint)seed).ToString("x8");
        }

        /// <summary>Fix pass 1 (the debug bench): the career car's banking ledger
        /// of the drive under way, set when it is armed, and its car.</summary>
        public static DamageLedger Current { get; private set; }
        public CarController Car => car;

        /// <summary>Damage events this drive (incidents that did anything).</summary>
        public int Events { get { int n = 0; foreach (var i in incidents) if (i.outcome.Any) n++; return n; } }

        // ================= arming =================
        /// <summary>
        /// The career car's ledger (CrashStopGap.Arm keeps the guards: a career
        /// drive, not a test drive, an edition with a career). Banks only onto
        /// the car this drive names (RaceHandoff.CarId) - never ActiveCar.
        /// Reads what the car carries: a crushed bar per zone, a leaking core.
        /// </summary>
        public static bool Arm(CarController car, CollisionResponder resp)
        {
            if (car == null || resp == null) return false;
            var s = LifeSim.LifeSimManager.State;
            string id = RaceHandoff.CarId;
            if (s == null || string.IsNullOrEmpty(id)) return false;
            var owned = s.FindCar(id);
            if (owned == null) return false;
            var L = new DamageLedger(car, resp, true, System.Guid.NewGuid().GetHashCode())
            {
                CarId = id, Day = s.day, Odo = owned.odoMiles, bumper = CrashStopGap.LiveBumper(), LookOnly = VisualOnly.In(s),
            };
            if (L.LookOnly) Debug.Log("[Damage] this drive: VISUAL ONLY");
            L.CarriedBars(owned);
            resp.Damage = L;
            Current = L;   // fix pass 1: the bench's handle on the drive under way
            DamageLook.Attach(car, L);   // R1a part 2a: the car shows its rows
            WheelScuff.Attach(car, L);   // damage round 2: its wheels read their curbs
            resp.Ledger = null;
            car.hitSteerPull = 0f;
            if (L.temp != null && L.baseWeep > L.temp.radiatorWeep) L.temp.radiatorWeep = L.baseWeep;
            return true;
        }

        // ================= contacts =================
        Transform Frame(out Vector3 centre)
        {
            var box = body != null ? body.box : null;
            centre = box != null ? box.center : Vector3.zero;
            if (box != null)
            {
                shell.half = box.size * 0.5f;
                var def = body.Def;
                shell.beltY = DamageModel.BeltOf(def, shell.half.y);
            }
            return box != null ? box.transform : Own;
        }

        void Hubs(Transform frame, Vector3 centre)
        {
            if (car == null || car.wheelHubs == null) return;
            for (int i = 0; i < 4 && i < car.wheelHubs.Length; i++)
                if (car.wheelHubs[i] != null) shell.hubs[i] = frame.InverseTransformPoint(car.wheelHubs[i].position) - centre;
            shell.tyreR = car.wheelRadiusFront > 0f ? car.wheelRadiusFront : car.wheelRadius;
        }

        Pulse Find(int id)
        {
            for (int i = 0; i < pulses.Count; i++) if (pulses[i].colliderId == id) return pulses[i];
            return null;
        }

        /// <summary>12-26: PSX_DAMAGE_LATE=0: a blow on something the car touched already is not heard, as before.</summary>
        public static bool LateOn = System.Environment.GetEnvironmentVariable("PSX_DAMAGE_LATE") != "0";
        /// <summary>This much speed taken in ONE step (7 mph, 18 g) is a blow, whatever the contact was until now.</summary>
        const float LateMps = 3f;

        /// <summary>
        /// A BLOW THAT COMES LATE. A hit was read from the step in which two things begin to touch, so a crash into something the car
        /// touched already was in no book: the floor lies on a barrier's edge and then the barrier stops the car (40 mph to nothing, no
        /// damage), or a car runs along one long rail and into the corner of the same rail. It is a hit from that step on.
        /// Not where the open one takes it in anyway: same direction, and under what it closed with. And on a thing that stands only
        /// with the speed the car had TOWARD it before the step: a floor on a curb's edge that the physics throws up at 5 to 12 m/s
        /// is no blow the car drove into (REVIEW 12-26).
        /// </summary>
        bool Late(Collision c, int cid, float now)
        {
            if (!LateOn) return false;
            float step = c.impulse.magnitude / Mathf.Max(1f, rb.mass);
            if (step < LateMps) return false;
            if (c.rigidbody == null && (resp == null || resp.Hits == null || -Vector3.Dot(resp.Hits.Before, PushOf(c)) < LateMps)) return false;
            var open = Find(cid);
            if (open == null || now - open.t0 > DamageModel.PulseSeconds) return true;
            if (open.roll) return false;
            return Mathf.Min(Mathf.Abs(Vector3.Dot(c.impulse, open.normal)) / Mathf.Max(1f, rb.mass), open.closing * open.ratio * DamageModel.CapFactor) < 0.5f * step;
        }

        /// <summary>The way the thing pushed the car in this step (the touch itself may lie flat under the car).</summary>
        static Vector3 PushOf(Collision c)
        {
            Vector3 n = Vector3.zero, d = c.impulse.normalized;
            for (int i = 0; i < c.contactCount; i++) n += c.GetContact(i).normal;
            return Vector3.Dot(d, n) < 0f ? -d : d;
        }

        /// <summary>A contact step (Enter opens a pulse; Stay adds to it for
        /// <see cref="DamageModel.PulseSeconds"/>; after that it is a scrape).</summary>
        public void OnContact(Collision c, bool enter, float now)
        {
            fed = null;
            if (car == null && !stands || rb == null || c == null) return;
            int n = c.contactCount;
            if (n == 0) return;
            _ = LookOnly;      // (the switch may have been turned since the last contact: then none of the open ones goes on)
            int cid = c.collider != null ? c.collider.GetHashCode() : 0;
            if (CrashShape.On) press.Feel(c, now, this);   // DAMAGE-1224: dragged along something? crushed between two things?
            bool late = !enter && Late(c, cid, now);
            if (!enter && !late)
            {
                lastContact = now;
                var open = Find(cid);
                // (let go of and touched again too lightly for a hit of its own: this is not the contact that hit is about)
                if (open != null && now - open.tSeen > DamageModel.MergeSeconds) { pulses.Remove(open); open = null; }
                if (open == null) { Rubbing(c, now); return; }
                open.tSeen = now;
                if (open.rub && now - open.t0 <= DamageModel.PulseSeconds) Unrub(open, now, Mathf.Abs(Vector3.Dot(c.impulse, open.normal)), c.collider);
                if (now - open.t0 <= CarHits.RealS) { Real(open.inc); Real(open.inc2); }
                if (now - open.t0 > DamageModel.PulseSeconds)
                {
                    // R1a part 2 (DamageRules.ScrapeOn): a held scrape adds no
                    // delta-V but keeps its incident open from the last contact
                    if (DamageRules.ScrapeOn) { Hold(open.inc, now); Hold(open.inc2, now); }
                    if (open.inc == null || open.inc.band > 1 || !Flank(open.inc.zone)) Rubbing(c, now);      // (one long wall: the hit it began with is not the scuff that runs along it)
                    return;
                }
                open.jn += Mathf.Abs(Vector3.Dot(c.impulse, open.normal));
                Grow(open, now);
                return;
            }
            // the push on the car: the contacts that pushed (as Measure does)
            Vector3 sum = Vector3.zero, all = Vector3.zero;
            float minY = float.PositiveInfinity;
            if (pts.Length < n) pts = new Vector3[n];
            Transform frame = Frame(out Vector3 centre);
            for (int i = 0; i < n; i++)
            {
                var cp = c.GetContact(i);
                all += cp.normal;
                if (cp.impulse.sqrMagnitude > 1e-8f) sum += cp.normal;
                pts[i] = frame.InverseTransformPoint(cp.point) - centre;
                if (pts[i].y < minY) minY = pts[i].y;
            }
            if (sum.sqrMagnitude < 1e-4f) sum = all;
            if (sum.sqrMagnitude < 1e-4f) return;
            Vector3 nW = sum.normalized;
            Vector3 rel = c.relativeVelocity;
            if (late)
            {
                nW = PushOf(c);
                if (c.rigidbody == null) rel = resp.Hits.Before;      // (what he had before this step; Late asked for it)
            }
            float closing = Mathf.Abs(Vector3.Dot(rel, nW));
            if (late && c.rigidbody != null) closing = Mathf.Max(closing, c.impulse.magnitude / Mathf.Max(1f, rb.mass));
            if (closing * DamageModel.CapFactor < 1f) { Rubbing(c, now); return; }     // under every band
            float vMag = rel.magnitude;
            Hubs(frame, centre);
            Vector3 local = CrashStopGap.PatchCentre(pts, n);
            Vector3 nL = frame.InverseTransformDirection(nW);
            bool upright = Vector3.Dot(Own.up, Vector3.up) > 0.25f;
            if (!DamageModel.Classify(shell, local, nL, upright, out int zone, out int side, out int corner, minY, nW.y)) return;

            var orb = c.rigidbody;
            float ratio = 1f;
            if (orb != null)
            {
                float mo = orb.GetComponent<CarController>() != null ? orb.mass : DamageModel.TrafficKg;
                ratio = mo / Mathf.Max(1f, rb.mass + mo);
            }
            var p = Find(cid);
            if (p == null) { p = new Pulse { colliderId = cid }; pulses.Add(p); }
            p.t0 = now; p.jn = Mathf.Abs(Vector3.Dot(c.impulse, nW)); p.closing = closing; p.ratio = ratio; p.normal = nW;
            p.roll = rolling && zone == DamageModel.ZRoof;
            p.inc = null;
            p.inc2 = null;
            p.tSeen = now;
            p.blow = default;
            if (p.roll && CrashShape.On) { p.blow = CrashShape.Read(c, frame, centre, nL, false); p.blow.d = nL; }      // DAMAGE-1224: where the roof met the ground (square to it: leaned, the push reached the fender before the roof)
            if (!p.roll)
            {
                bool glancing = zone != DamageModel.ZUnder && zone != DamageModel.ZRoof &&
                                vMag > 0.01f && closing / vMag < DamageModel.GlancingIncidence;
                bool narrow = orb == null && DamageModel.IsNarrow(c.collider);
                if (zone == DamageModel.ZUnder && (airborne || now <= dropUntil))
                    p.inc = Land(now);                                // the landing of a DROP takes its belly pulse
                // a rub along something that stands: by what it PUSHES, not by how fast it closes - the end face of the next piece of a
                // barrier closes at the car's full speed and pushes nothing (80 mph: 4 hits). It is a rub until it pushes harder (Unrub)
                bool rub = orb == null && !narrow && (zone == DamageModel.ZSide || zone == DamageModel.ZCorner || glancing || Scuffing(zone, side, now)) && !Hard(p, zone);
                if (p.inc == null)
                    p.inc = JoinOrOpen(DamageModel.KHit, zone, side, corner, now, narrow, glancing,
                                       c.collider != null ? c.collider.name : "?", rub);
                p.narrow = narrow; p.glancing = glancing; p.zone = zone; p.side = side; p.corner = corner; p.frontCos = SrsBag.FrontCos(nL);
                p.rub = rub && p.inc != null && (p.inc.zone != zone || p.inc.corner != corner);
                if (CrashShape.On && zone != DamageModel.ZUnder) p.blow = CrashShape.Read(c, frame, centre, nL, narrow);   // DAMAGE-1224: where, which way, how wide
                if (p.inc != null) p.inc.frontCos = Mathf.Max(p.inc.frontCos, SrsBag.FrontCos(nL));   // R1a part 2a
                if (p.inc != null && p.inc.t0 == now && orb != null) p.inc.struck = StruckBy(orb, c, zone, corner);
                // R1a part 2 (DamageRules.SpanZone): a push above the belt at the
                // car's end reached the panel under the glass as well
                int z2 = p.inc != null && p.inc.kind == DamageModel.KHit ? DamageRules.SpanZone(shell, local, nL, zone) : DamageModel.ZNone;
                if (z2 != DamageModel.ZNone)
                    p.inc2 = JoinOrOpen(DamageModel.KHit, z2, side, -1, now, narrow, glancing,
                                        c.collider != null ? c.collider.name : "?");
            }
            lastContact = now;
            fed = p.inc ?? p.inc2;
            Lost(p.inc); Lost(p.inc2);
            Grow(p, now);
            Real(p.inc); Real(p.inc2);
        }

        /// <summary>12-25: what the car really lost so far, onto the hit (the retire line's measure, DamageRules.Lost).</summary>
        bool Lost(Incident inc)
        {
            if (inc == null || resp == null || resp.Hits == null || resp.Hits.LostNow <= inc.lost) return false;
            inc.lost = resp.Hits.LostNow;
            return true;
        }
        void Real(Incident inc) { if (Lost(inc) || (inc != null && inc.fail == DamageRules.FailNone && inc.lost >= DamageRules.FailMps)) { if (DamageRules.RealStopOn) CheckFail(inc); } }

        void Grow(Pulse p, float now)
        {
            float dv = Mathf.Min(p.jn / Mathf.Max(1f, rb.mass), p.closing * p.ratio * DamageModel.CapFactor);
            if (p.roll)
            {
                if (dv > rollRoofDv) { rollRoofDv = dv; if (p.blow.on) rollBlow = p.blow; }
                return;
            }
            GrowInc(p.inc, dv, p.rub ? Mathf.Min(p.closing, dv) : p.closing, now);      // (a rub's closing speed is a promise nothing came of)
            GrowInc(p.inc2, dv, p.closing, now);
            if (p.blow.on && CrashShape.Grow(p.inc, ref p.blow, dv, p.narrow, p.glancing)) ShapeVersion++;   // DAMAGE-1224: ...and how deep
        }

        /// <summary>Does this contact push harder than a scuff does (band 2 and up), by what it has pushed so far?</summary>
        bool Hard(Pulse p, int zone, float more = 0f) =>
            DamageModel.Band(zone, Mathf.Min((p.jn + more) / Mathf.Max(1f, rb.mass), p.closing * p.ratio * DamageModel.CapFactor), bumper, false, false, false) > 1;

        /// <summary>A contact that joined a running scrape on another part of the same flank (OneScrape) and now pushes like a hit: it is one,
        /// and gets its own.</summary>
        void Unrub(Pulse p, float now, float more, Collider c)
        {
            if (!Hard(p, p.zone, more)) return;
            p.rub = false;
            p.inc = JoinOrOpen(DamageModel.KHit, p.zone, p.side, p.corner, now, p.narrow, p.glancing, c != null ? c.name : "?");
            p.inc.frontCos = Mathf.Max(p.inc.frontCos, p.frontCos);
        }

        void GrowInc(Incident inc, float dv, float closing, float now)
        {
            if (inc == null) return;
            inc.tLast = now;
            // A hit that is still being pushed is where the car is: the place was only written when a contact began, and at 80 km/h along a
            // barrier of 4 m pieces the next piece began 4 m on, which is where MergeMetres ends - one scrape was booked 16 times (12-26).
            if (inc.kind == DamageModel.KHit && car != null) inc.pos = car.transform.position;
            if (inc.kind == DamageModel.KDrop) return;     // the belly pulse of a DROP is the drop's (its landing speed)
            bool faster = closing > inc.closing;           // R1a part 2: the AI's retire line reads the closing speed
            if (faster) inc.closing = closing;
            if (dv > inc.dv) { inc.dv = dv; Reresolve(inc); }
            else if (faster) CheckFail(inc);
        }

        /// <summary>R1a part 2: a held scrape keeps its hit open (no delta-V).</summary>
        void Hold(Incident inc, float now)
        {
            if (inc == null || inc.kind != DamageModel.KHit || car == null) return;
            inc.tLast = now;
            inc.pos = car.transform.position;
        }

        /// <summary>12-26: a touch too light for a hit of its own still belongs to the scuff that runs on that flank. The next pieces of a barrier
        /// are met with next to no closing speed; nobody kept the scrape alive, 4 m on it was forgotten and the next bump opened another hit.</summary>
        void Rubbing(Collision c, float now)
        {
            if (!DamageRules.ScrapeOn || c.rigidbody != null || car == null || c.contactCount == 0) return;
            for (int i = incidents.Count - 1; i >= Mathf.Max(0, incidents.Count - 8); i--)
            {
                var o = incidents[i];
                if (now - o.tLast > DamageModel.MergeSeconds || o.kind != DamageModel.KHit || o.look != LookOnly || o.band > 1 || o.side == 0 || !Flank(o.zone)) continue;
                Transform frame = Frame(out Vector3 centre);
                for (int k = 0; k < c.contactCount; k++)
                {
                    var cp = c.GetContact(k);
                    if (Mathf.Abs(cp.normal.y) > DamageModel.VerticalDot || (frame.InverseTransformPoint(cp.point) - centre).x * o.side <= 0f) continue;      // (the road; the other flank)
                    Hold(o, now);
                    fed = o;
                    return;
                }
            }
        }

        // ---- 12-26 (owner's coordinator): a hit counts once ----
        /// <summary>PSX_DAMAGE_ONCE=0: a hit takes body and paint off twice, by what was booked for it and by the drive's score, as before.</summary>
        public static bool OnceOn = System.Environment.GetEnvironmentVariable("PSX_DAMAGE_ONCE") != "0";
        Incident fed;         // the hit the newest contact went to
        float rollKnock;      // ... of a roll that is still going on

        /// <summary>The drive's damage score grew by this much with the contact just read (CollisionResponder): it is that hit's.</summary>
        public void Knock(float score)
        {
            if (fed != null) fed.knock += score;
            else if (rolling) rollKnock += score;
        }

        /// <summary>The share of the drive's damage score that its hits' own losses of body (and of paint) stand for already. The score takes
        /// only the rest off the car: scraping along something, knocks too small for a hit, and what a hit put into the score beyond its
        /// own loss. So a hit counts once, by the larger of the two.</summary>
        public void Carried(out float body, out float paint)
        {
            body = paint = 0f;
            if (!OnceOn) return;
            foreach (var i in incidents)
            {
                body += Mathf.Min(i.knock, i.outcome.bodyLoss / LifeSim.LifeRules.BodyDamagePerHit);
                paint += Mathf.Min(i.knock, i.outcome.paintLoss / LifeSim.LifeRules.PaintDamagePerHit);
            }
        }

        /// <summary>R1a part 2: the structural FAIL (DamageRules), acted on once a drive.</summary>
        void CheckFail(Incident inc)
        {
            if (inc == null || inc.fail != DamageRules.FailNone || LookOnly || inc.look) return;
            if (Banks && LifeSim.DebugCarOps.DamageOff(LifeSim.LifeSimManager.State)) return;   // the bench's VEHICLE DAMAGE off: no FAIL, whoever asks
            int f = DamageRules.FailOf(inc);
            if (f == DamageRules.FailNone) return;
            inc.fail = f;
            if (Failed != DamageRules.FailNone) return;
            Failed = f;
            FailHitId = inc.hitId;
            if (Acts) DamageRules.OnFail(car, inc, f);
        }

        /// <summary>The other car's nose (its front third) met this car, and this
        /// car's nose did not meet it: a rear-ending or a T-bone by the other.</summary>
        static bool StruckBy(Rigidbody orb, Collision c, int zone, int corner)
        {
            var oc = orb.GetComponent<CarController>();
            if (oc == null || c.contactCount == 0) return false;
            bool myNose = zone == DamageModel.ZFront || (zone == DamageModel.ZCorner && corner >= 0 && corner < 2);
            if (myNose) return false;
            var ob = oc.GetComponent<BoxCollider>();
            float half = ob != null ? ob.size.z * 0.5f : 2.2f;
            float cz = ob != null ? ob.center.z : 0f;
            Vector3 o = oc.transform.InverseTransformPoint(c.GetContact(0).point);
            return o.z - cz > half * 0.33f;
        }

        Incident JoinOrOpen(int kind, int zone, int side, int corner, float now, bool narrow, bool glancing, string what, bool rub = false)
        {
            Incident scrape = null;
            Vector3 at = car != null ? car.transform.position : Vector3.zero;
            for (int i = incidents.Count - 1; i >= 0; i--)
            {
                var o = incidents[i];
                if (o.kind != kind) continue;
                if (kind != DamageModel.KWheel && o.look != LookOnly) continue;      // (a real hit and a look never are one hit, nor one scrape)
                bool here = o.zone == zone && o.corner == corner;
                if (!here && !(rub && scrape == null && OneScrape(o, zone, side))) continue;
                if (DamageSides.On && o.side * side < 0) continue;   // DAMAGE-1219: the other flank is its own hit
                // (a car that scrapes along a bank at 50 mph leaves it for half a second at a time and is 11 m on: a rub goes by the time alone)
                if (now - o.tLast > DamageModel.MergeSeconds || !(rub && o.band <= 1) && (o.pos - at).magnitude > DamageModel.MergeMetres) continue;
                if (!here) { scrape = o; continue; }
                o.pos = at;
                o.narrow |= narrow;
                o.glancing &= glancing;
                return o;
            }
            if (scrape != null) { scrape.pos = at; return scrape; }
            var inc = new Incident
            {
                hitId = NewHitId(), kind = kind, zone = zone, side = side, corner = corner, t0 = now, tLast = now,
                pos = at, narrow = narrow, glancing = glancing, what = what ?? "", look = LookOnly && kind != DamageModel.KWheel,
                draws = DrawOverride != null ? DrawOverride() : DamageModel.Draw(rng),
            };
            incidents.Add(inc);
            return inc;
        }

        /// <summary>12-26: one running scrape is one hit. Along a barrier made of pieces the side, a corner and an end of the car touch the
        /// next piece in turn, and each was counted by itself (80 mph, pieces of 4 m: 15 hits). A rub joins the scuff that runs on the same
        /// flank; anything that hits harder, and any hit of band 2 and up, stays by itself.</summary>
        static bool OneScrape(Incident o, int zone, int side) =>
            o.band <= 1 && o.side * side > 0 && Flank(o.zone) && Flank(zone);
        /// <summary>12-29: a scuff runs on that flank at this moment, on another part of the car. The nose that then touches the same rock face lightly
        /// was turned into it by that very scrape (50 mph along the rocks: a third hit 0.1 s after the second), and it touches it squarely, so
        /// "glancing" did not catch it. Pushes it harder later, it still becomes a hit of its own (Unrub).</summary>
        bool Scuffing(int zone, int side, float now)
        {
            for (int i = incidents.Count - 1; i >= Mathf.Max(0, incidents.Count - 8); i--)
            {
                var o = incidents[i];
                if (o.kind == DamageModel.KHit && o.look == LookOnly && o.zone != zone && now - o.tLast <= DamageModel.MergeSeconds && OneScrape(o, zone, side)) return true;
            }
            return false;
        }
        static bool Flank(int zone) => zone == DamageModel.ZSide || zone == DamageModel.ZCorner || zone == DamageModel.ZFront || zone == DamageModel.ZRear;

        int NewHitId()
        {
            int id;
            do { id = rng.Next(1, int.MaxValue); } while (incidents.Exists(i => i.hitId == id));
            return id;
        }

        /// <summary>Re-read an incident against its own dice (it only grows).</summary>
        void Reresolve(Incident inc)
        {
            int band;
            if (inc.kind == DamageModel.KBottom) band = DamageModel.BottomBand(inc.dv);
            else if (inc.kind == DamageModel.KDrop) band = DamageModel.DropBand(inc.dv);
            else if (inc.kind == DamageModel.KRoll) band = DamageModel.RollBand(inc.dv, inc.quarters);
            else if (inc.kind == DamageModel.KWater) band = 1;
            else
            {
                inc.barGone = (inc.zone == DamageModel.ZFront || inc.zone == DamageModel.ZRear) && barCrushed[inc.zone] && !BarThisIncident(inc);
                band = DamageModel.Band(inc.zone, inc.dv, bumper, inc.narrow, inc.glancing, inc.barGone);
            }
            if (band < inc.band) band = inc.band;
            inc.band = band;
            if (Banks && LifeSim.DebugCarOps.DamageOff(LifeSim.LifeSimManager.State))
            {
                // TEST RULE (owner 2026-12-13, the bench's RULES page: VEHICLE DAMAGE off, a debug career
                // only): the car takes nothing from this - no rows, no bags, no structural FAIL. The
                // driver is still read (DEATH and CONCUSSION are their own switches).
                if (!inc.look && !LookOnly) LifeSim.CrashFates.OnIncident(car, inc, Banks);
                dirty = true;
                return;
            }
            DamageModel.Resolve(inc, bumper);
            SrsBag.AfterResolve(inc, Acts && !inc.look);   // R1a part 2a: crush order + bags (+ the arcade's FULL)
            if (inc.look) VisualOnly.Strip(inc);
            CheckFail(inc);
            if (!inc.look && !LookOnly) LifeSim.CrashFates.OnIncident(car, inc, Banks);   // R1c-A: the driver
            ApplyLive();
        }

        /// <summary>The bar this very incident crushed does not multiply it.</summary>
        bool BarThisIncident(Incident inc) => barFrom != null && barFrom[inc.zone] == inc.hitId;
        readonly int[] barFrom = new int[3];

        // ================= strikes, rolls, drops, water =================
        /// <summary>A bump-stop strike: the struck wheel's CORNER column at 6 / 8 / 10 m/s.</summary>
        public void Bottom(int wheel, float mps, float now)
        {
            if (wheel < 0 || wheel > 3 || DamageModel.BottomBand(mps) <= 0) return;
            var inc = JoinOrOpen(DamageModel.KBottom, DamageModel.ZCorner, wheel % 2 == 0 ? -1 : 1, wheel, now, false, false, "bump stop");
            inc.tLast = now;
            if (mps <= inc.dv) return;
            inc.dv = mps;
            Reresolve(inc);
        }

        bool rolling, rollConfirmed, rollLatched, airborne, waterDone;
        float rollAngle, rollRoofDv, restT, rollStart, peakY, vDown, airStart, dropUntil, lastContact = -100f;
        CrashShape.Blow rollBlow;
        Vector3 prevUp = Vector3.up;
        Incident dropInc;

        /// <summary>Every physics step: rolls, drops, water, closing, the file.</summary>
        public void Tick(float dt, float now)
        {
            if (car == null || rb == null) return;
            Vector3 up = car.transform.up;
            float upDot = Vector3.Dot(up, Vector3.up);
            // ROLL: from the first big tilt to rest (or back on the wheels)
            if (rollLatched && upDot > 0.9f) rollLatched = false;   // back on its wheels: the next roll is a new one
            if (!rolling && !rollLatched && upDot < 0.9f) { rolling = true; rollConfirmed = false; rollAngle = 0f; rollRoofDv = 0f; rollBlow = default; restT = 0f; rollStart = now; }
            if (rolling)
            {
                rollAngle += Vector3.Angle(prevUp, up);
                if (upDot < 0.25f) rollConfirmed = true;
                bool still = rb.linearVelocity.magnitude < 0.6f && rb.angularVelocity.magnitude < 0.6f;
                restT = still ? restT + dt : 0f;
                bool backUp = upDot > 0.9f && Grounded() >= 2;
                if (backUp && !rollConfirmed) rolling = false;
                else if (rollConfirmed && (restT > 0.75f || (backUp && now - rollStart > 0.5f)))
                {
                    rolling = false;
                    rollLatched = upDot < 0.9f;   // banked once while it lies there
                    BankRoll(Mathf.FloorToInt(rollAngle / 90f), rollRoofDv, now);
                }
            }
            prevUp = up;
            // DROP: airborne with no wheel down and no contact, then down again
            int g = Grounded();
            bool touching = now - lastContact < 0.05f;
            if (!airborne && g == 0 && !touching && !rolling) { airborne = true; airStart = now; peakY = car.transform.position.y; vDown = 0f; }
            if (airborne)
            {
                peakY = Mathf.Max(peakY, car.transform.position.y);
                vDown = Mathf.Max(vDown, -rb.linearVelocity.y);
                if (g > 0 || touching) Land(now);
            }
            if (dropInc != null && now > dropUntil) dropInc = null;
            // WATER: the car's origin half a metre under the drawn sea
            if (!waterDone && stuck != null && stuck.UnderWater(DamageModel.SeaDepthM))   // (water-1221) any drawn water
            {
                waterDone = true;
                BankWater(Running(), now);
            }
            // close: the census hears each finished incident once
            foreach (var inc in incidents)
                if (!inc.reported && now - inc.tLast > DamageModel.MergeSeconds + DamageModel.PulseSeconds)
                {
                    inc.reported = true;
                    DamageModel.Report(resp, inc);
                }
            for (int i = pulses.Count - 1; i >= 0; i--)
                if (now - pulses[i].t0 > DamageModel.PulseSeconds &&
                    (!DamageRules.ScrapeOn || now - pulses[i].tSeen > DamageModel.MergeSeconds)) pulses.RemoveAt(i);
            if (Banks && dirty && now - lastWrite >= 2f) Flush(now);
        }

        StuckRecovery stuckRef;
        bool stuckLooked;
        StuckRecovery stuck
        {
            get
            {
                if (!stuckLooked) { stuckLooked = true; stuckRef = car != null ? car.GetComponent<StuckRecovery>() : null; }
                return stuckRef;
            }
        }

        int Grounded()
        {
            int g = 0;
            var w = car.wheelContacts;
            if (w != null) for (int i = 0; i < w.Length; i++) if (w[i].grounded) g++;
            return g;
        }

        bool Running()
        {
            if (temp != null && temp.Seized) return false;
            var tank = car.GetComponent<FuelTank>();
            return tank == null || !tank.Empty;
        }

        /// <summary>The landing of a fall: a DROP when it fell far enough.
        /// Null when it was only a hop.</summary>
        Incident Land(float now)
        {
            if (!airborne) return dropInc;
            airborne = false;
            float fall = peakY - car.transform.position.y;
            if (now - airStart < 0.3f || fall < DamageModel.DropMinM) return null;
            float landing = Mathf.Max(vDown, Mathf.Sqrt(2f * 9.81f * fall));
            return PlantDrop(landing, now);
        }

        /// <summary>A DROP landed at <paramref name="landing"/> m/s (public for
        /// the self-test): the UNDER table at landing less the suspension's
        /// share; the stops strike on their own (Bottom).</summary>
        public Incident PlantDrop(float landing, float now)
        {
            var inc = JoinOrOpen(DamageModel.KDrop, DamageModel.ZUnder, 0, -1, now, false, false, "drop");
            inc.tLast = now;
            dropInc = inc;
            dropUntil = now + DamageModel.MergeSeconds;
            if (landing > inc.dv) { inc.dv = landing; Reresolve(inc); }
            return inc;
        }

        /// <summary>A ROLL banked when it comes to rest (public for the test).</summary>
        public Incident BankRoll(int quarters, float roofDv, float now)
        {
            var inc = JoinOrOpen(DamageModel.KRoll, DamageModel.ZRoof, 0, -1, now, false, false, "roll");
            inc.quarters = Mathf.Max(inc.quarters, quarters);
            inc.knock += rollKnock; rollKnock = 0f;
            inc.tLast = now;
            inc.dv = Mathf.Max(inc.dv, roofDv);
            Reresolve(inc);
            // DAMAGE-1224: the roof goes in where it met the ground
            if (CrashShape.On && rollBlow.on && inc.band > 0)
            {
                float depth = DentRules.Depth(DamageModel.ZRoof, inc.dv, false, false);
                if (depth >= 0.006f && CrashShape.Put(inc, ref rollBlow, depth, 0f, 0)) ShapeVersion++;
            }
            rollBlow = default;
            return inc;
        }

        /// <summary>The car went into the water (public for the test).</summary>
        public Incident BankWater(bool running, float now)
        {
            var inc = JoinOrOpen(DamageModel.KWater, DamageModel.ZUnder, 0, -1, now, false, false, "water");
            inc.running = running;
            inc.tLast = now;
            inc.dv = Mathf.Max(inc.dv, 0.01f);
            Reresolve(inc);
            if (Acts && !inc.look && inc.outcome.hydrolock && temp != null && !temp.Seized)
                temp.Seize("went into the water running and stopped dead");
            return inc;
        }

        /// <summary>
        /// Damage round 2: a wheel's side struck a curb, a wall, a barrier, a
        /// rock (WheelScuff reads the contact; <paramref name="stage"/> 1-3 from
        /// its closing speed <paramref name="vn"/> and its rub). One incident
        /// per strike, raised as it worsens; its row is that wheel's rash.
        /// No pulse: no bags, no FAIL, no injury.
        /// </summary>
        public Incident Wheel(int corner, int stage, float vn, string what, float now)
        {
            if (corner < 0 || corner > 3 || stage <= 0) return null;
            // (12-13) the bench's RULES: VEHICLE DAMAGE off - no kerb rash either
            if (Banks && LifeSim.DebugCarOps.DamageOff(LifeSim.LifeSimManager.State)) return null;
            var inc = JoinOrOpen(DamageModel.KWheel, DamageModel.ZCorner, corner % 2 == 0 ? -1 : 1, corner, now, false, false, what);
            inc.tLast = now;
            if (!string.IsNullOrEmpty(what) && string.IsNullOrEmpty(inc.what)) inc.what = what;
            if (vn > inc.dv) inc.dv = vn;
            if (stage <= inc.band) return inc;
            inc.band = Mathf.Min(stage, 3);
            DamageModel.Resolve(inc, bumper);
            ApplyLive();
            return inc;
        }

        /// <summary>A hit with no Collision (the self-test and the debug bench):
        /// the same incident rules as a real contact.</summary>
        public Incident PlantHit(int zone, int side, int corner, float dv, float now, bool narrow = false, bool glancing = false)
        {
            var inc = JoinOrOpen(DamageModel.KHit, zone, side, corner, now, narrow, glancing, "planted");
            inc.tLast = now;
            if (dv > inc.dv) { inc.dv = dv; Reresolve(inc); }
            return inc;
        }

        // ================= live =================
        /// <summary>Onto the car, now, from every incident of the drive
        /// (absolute: applying twice is applying once).</summary>
        void ApplyLive()
        {
            dirty = true;
            int aBand = 0, aSide = 0;
            float rad = 0f, leak = 0f;
            bool exhaust = false;
            foreach (var inc in incidents)
            {
                var o = inc.outcome;
                if (o.alignSeverity > 0 && CrashStopGap.NewAlignWins(aBand, o.alignSeverity)) { aBand = o.alignSeverity; aSide = o.alignSide; }
                rad += o.radiatorLoss;
                leak = Mathf.Max(leak, o.leakPctMin);
                BarsOf(inc);
                foreach (var r in o.rows) if (r.id == DamageModel.ExhaustId) exhaust = true;
            }
            // (a look has none of this in it. What a real hit of this drive did stays on the car, whatever the switch says now)
            if (!Banks && !Acts || car == null) return;
            car.hitSteerPull = aBand > 0 ? aSide * CrashStopGap.PullDeg(aBand) : 0f;
            if (exhaust && !exhaustApplied) { exhaustApplied = true; car.faultAccelMult *= DamageModel.ExhaustPower; }
            if (temp == null) return;
            rad = Mathf.Min(rad, 100f);
            float more = rad - radiatorApplied;
            if (more > 0f)
            {
                temp.radiatorHit += more;
                temp.radiatorCond = Mathf.Max(0f, temp.radiatorCond - more);
                radiatorApplied = rad;
            }
            float w = Mathf.Max(baseWeep, DamageModel.WeepFor(leak));
            if (w > temp.radiatorWeep) temp.radiatorWeep = w;
        }

        // ================= the debug bench (fix pass 1) =================
        /// <summary>
        /// The bench's CLEAR ALL FAULTS: this drive's damage is forgotten as a
        /// shop would put it right - every incident (nothing is left to bank),
        /// the FAIL, the crushed bars, the radiator's hit and weep, the coolant
        /// topped up. The car's own rows are the bench's (car.faults, cleared
        /// first); call <see cref="Relive"/> after the applier re-specs the car.
        /// </summary>
        public void Forget()
        {
            Forgotten += incidents.Count;
            incidents.Clear();
            // (12-26: the drive's damage score went on to the end and still took body and paint off the cleared car, with no row to show for it)
            if (ForgetsScore && resp != null) resp.ResetDamage();
            pulses.Clear();
            dropInc = fed = null;
            rollKnock = 0f;
            Failed = FailHitId = 0;
            radiatorApplied = 0f;
            dirty = false;
            if (temp != null) temp.coolantPct = 100f;
        }

        /// <summary>Hits of this drive the bench's CLEAR ALL FAULTS took away.</summary>
        public int Forgotten { get; private set; }
        /// <summary>False = as before 12-26 (for the check that shows the difference).</summary>
        public static bool ForgetsScore = true;

        /// <summary>For the log, when he leaves or restarts from the pause menu: what this drive did to the car and what of it was booked
        /// (12-26: a car came home whole after two big hits, and nothing in the log could say why).</summary>
        public static string Story(CarController car, int booked)
        {
            var r = car != null ? car.GetComponent<CollisionResponder>() : null;
            var L = r != null ? r.Damage : null;
            if (L == null || !L.Banks) return "no damage is kept on this drive";
            Incident worst = null; int any = 0;
            foreach (var i in L.incidents) { if (i.outcome.Any) any++; if (worst == null || i.dv > worst.dv) worst = i; }
            return L.incidents.Count + " hit(s) on " + L.CarId + ", " + any + " with damage" +
                   (worst != null ? ", the hardest " + DamageModel.ZoneName(worst.zone) + " " + worst.dv.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " m/s" : "") +
                   "; " + booked + " booked now" + (L.Forgotten > 0 ? "; " + L.Forgotten + " cleared on the bench before" : "") +
                   (L.LookOnly ? "; VISUAL ONLY" : "") + (LifeSim.DebugCarOps.DamageOff(LifeSim.LifeSimManager.State) ? "; VEHICLE DAMAGE is OFF" : "");
        }

        /// <summary>A bench switch turned a row off: it goes from this drive's
        /// incidents too (with what only it did: a radiator row's leak, the
        /// alignment's pull, a FAIL row's FAIL). Returns the rows taken.</summary>
        public int DropRows(string id)
        {
            if (string.IsNullOrEmpty(id)) return 0;
            int n = 0;
            bool fail = LifeSim.CrashFates.IsFailRow(id), align = id == LifeSim.FaultCatalog.AlignmentId;
            foreach (var inc in incidents)
            {
                var o = inc.outcome;
                n += o.rows.RemoveAll(r => r.id == id);
                if (id == DamageModel.RadiatorId) { o.radiatorLoss = 0f; o.leakPctMin = 0f; }
                if (align && o.alignSeverity > 0) { o.alignSeverity = 0; n++; }
                if (fail && inc.fail != DamageRules.FailNone) { inc.fail = DamageRules.FailNone; n++; }
            }
            if (fail) { Failed = FailHitId = 0; }
            if (n > 0) dirty = true;
            return n;
        }

        /// <summary>
        /// After the bench changed the car (the applier has re-specced it):
        /// this drive's live effects from scratch onto what the car now carries
        /// - the crushed bars and the base weep re-read from its rows, the pull,
        /// the radiator's hit and weep set (not only raised), the exhaust's cut
        /// once more on the applier's fresh power, a FAIL that still stands
        /// keeping the car stopped. <paramref name="accelFresh"/>: the applier
        /// just reset faultAccelMult.
        /// </summary>
        public void Relive(List<LifeSim.CarFault> carries, bool accelFresh)
        {
            for (int z = 0; z < barCrushed.Length; z++) { barCrushed[z] = false; barFrom[z] = 0; }
            baseWeep = 0f;
            if (carries != null)
                foreach (var f in carries)
                {
                    if (f == null) continue;
                    if (f.id == DamageModel.BarId && !f.patched && (f.zone1 == DamageModel.ZFront || f.zone1 == DamageModel.ZRear)) barCrushed[f.zone1] = true;
                    if (f.id == DamageModel.RadiatorId) baseWeep = Mathf.Max(baseWeep, DamageModel.WeepFor(DamageModel.LeakFor(f.stage)));
                }
            Failed = FailHitId = 0;
            foreach (var inc in incidents)
                if (inc.fail != DamageRules.FailNone && Failed == DamageRules.FailNone) { Failed = inc.fail; FailHitId = inc.hitId; }
            if (accelFresh) exhaustApplied = false;
            float rad = 0f, leak = 0f;
            foreach (var inc in incidents) { rad += inc.outcome.radiatorLoss; leak = Mathf.Max(leak, inc.outcome.leakPctMin); }
            rad = Mathf.Min(rad, 100f);
            if (Banks && temp != null)
            {
                temp.radiatorHit = rad;
                temp.radiatorCond = Mathf.Max(0f, RaceHandoff.RadiatorCond - rad);
                temp.radiatorWeep = Mathf.Max(baseWeep, DamageModel.WeepFor(leak));
            }
            radiatorApplied = rad;
            if (Banks && car != null)
            {
                car.hitSteerPull = 0f;
                if (Failed == DamageRules.FailNone && car.faultAccelMult <= 0f && accelFresh == false) car.faultAccelMult = RaceHandoff.AccelMult;
            }
            ApplyLive();
            if (Banks && car != null && Failed != DamageRules.FailNone) car.faultAccelMult = 0f;   // the FAIL still stands
            if (incidents.Count == 0) dirty = false;
        }

        // ================= the file =================
        /// <summary>Write the small damage file now (nothing when nothing
        /// happened, or not a career car).</summary>
        public void Flush(float now = -1f)
        {
            if (!Banks || !dirty) return;
            dirty = false;
            lastWrite = now >= 0f ? now : Time.time;
            var f = new LifeSim.DamageBank.DamageFile { carId = CarId, day = Day, odo = Odo, drive = DriveTag };
            foreach (var inc in incidents)
                // (12-13) VEHICLE DAMAGE off leaves an incident no rows: it is still banked when it hurt the driver
                if (inc.outcome.Any || (inc.injury > LifeSim.CrashFates.None && LifeSim.DebugCarOps.DamageOff(LifeSim.LifeSimManager.State)))
                    f.incidents.Add(LifeSim.DamageBank.Record(inc));
            if (f.incidents.Count > 0) LifeSim.DamageBank.Write(f, now >= 0f);      // (in a drive: beside it, DAMAGE-1224)
            else if (LifeSim.DebugCarOps.LiveOn)
            {
                // fix pass 1: the bench took every row this drive wrote - its file goes too
                try { LifeSim.DamageBank.Settle("the drive's file goes"); var path = LifeSim.DamageBank.PathFor(CarId, DriveTag); if (System.IO.File.Exists(path)) System.IO.File.Delete(path); }
                catch (System.Exception e) { Debug.LogWarning("[Damage] could not drop the emptied damage file: " + e.Message); }
            }
        }

        /// <summary>Write the file and fold every damage file into the career
        /// now (exit stamps, QUIT, the tow, RESTART). Once per hitId.</summary>
        public static int FoldNow(DamageLedger L)
        {
            if (L != null) L.Flush();
            var s = LifeSim.LifeSimManager.State;
            int n = LifeSim.DamageBank.FoldFiles(s);
            if (n > 0) LifeSim.LifeSimManager.Save();
            return n;
        }
    }
}
