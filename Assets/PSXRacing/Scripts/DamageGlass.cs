using UnityEngine;
using PSXRacing.LifeSim;

namespace PSXRacing
{
    /// <summary>
    /// DAMAGE ROUND 2 (owner on PC48, 2026-11-16: "the broken glass effect is
    /// very poor and does not communicate the damage to me"). WHICH PANE BROKE,
    /// HOW, AND WHERE, from the car's damage rows - nothing new is saved:
    ///   a FRONT hit that crumpled the nose (panel_damage stage 3) cracks the
    ///     windscreen low on the struck side (a chip and a crack running from
    ///     it); with the bar pushed back (bumper_bar stage 2+: the rails band)
    ///     the strike is a spider web;
    ///   a SIDE hit crazes that side's glass (a dented door, stage 2) or
    ///     shatters it (stage 3);
    ///   a REAR hit that crumpled the tail crazes the rear glass, and shatters
    ///     it with the bar pushed back;
    ///   a ROOF row (roof_glass: a brush of the glass, a roll, a drop onto the
    ///     roof): stage 1 a stone chip under 4.5 m/s, else a crack; stage 2 a
    ///     web on the windscreen and every tempered pane crazed; stage 3 the
    ///     web and every tempered pane shattered.
    /// The strike is placed by the incident (its side, and a seed off its
    /// hitId: the same crack every time the car is shown, in the drive and in
    /// every view). The windscreen is laminated (chip / crack / web, still
    /// glass between the cracks); the side and rear glass tempered (crazed
    /// white / a hole with jagged remnants and the cabin through it):
    /// PSXCarGlass.cginc draws them, and a broken lamp's lens in shards.
    /// PSX_DMG_GLASS2=0: the first cut (one contour web on every pane).
    /// </summary>
    public static class DamageGlass
    {
        public static bool On = System.Environment.GetEnvironmentVariable("PSX_DMG_GLASS2") != "0";

        /// <summary>Windscreen states; tempered states.</summary>
        public const float Chip = 1f / 3f, Crack = 2f / 3f, Web = 1f, Crazed = 0.5f, Shattered = 1f;
        /// <summary>
        /// DAMAGE-1224, behind the LAB row "crashbody" (owner, 12-25, on the picture of a corner hit: "Windshield looks like
        /// it was hit with a baseball. This doesn't make sense for most crashes"):
        ///   a chip, a star or a web only where something TOUCHED the glass (a roof_glass row: a roll, a brush, another
        ///   car's body); a web only with the roof crushed onto it;
        ///   a crumpled nose alone leaves the windscreen whole. With the bar pushed back as well (the cowl and the front
        ///   pillars have moved) one or two long thin cracks run in from its EDGE, at the lower corner on the struck side;
        ///   a hard blow on one roof edge or pillar does the same from that upper corner;
        ///   the side and rear glass is tempered: whole, or gone (a crumpled door, a tail pushed back past its bar, the side
        ///   a roll came down on). It never hangs there half white.
        /// The rows are the old ones, so an old save shows the new picture.
        /// </summary>
        public static bool ByTouch => CrashShape.On && !OldRule;
        /// <summary>For a bench's "before" picture.</summary>
        public static bool OldRule;
        /// <summary>The windscreen cracked from its edge, nothing struck it. hitW: x -1 / 1 which corner, y 0 the lower or 1 the upper.</summary>
        public const float Edge = 0.5f;
        /// <summary>From here a nose hit reaches the cowl and the pillars' feet (34 mph into something solid).</summary>
        public const float CowlMps = 15f;
        static bool IsEdge(float state) => state > 0.45f && state < 0.55f;
        /// <summary>A brush of the glass under this is a stone-chip-sized mark.</summary>
        public const float ChipBelowMps = 4.5f;

        static readonly int OnId = Shader.PropertyToID("_PSXGlsOn"), SId = Shader.PropertyToID("_PSXGlsS"),
            WId = Shader.PropertyToID("_PSXGlsW"), XId = Shader.PropertyToID("_PSXGlsX"), LId = Shader.PropertyToID("_PSXGlsL"),
            TId = Shader.PropertyToID("_PSXGlsT"), FId = Shader.PropertyToID("_PSXGlsF");

        /// <summary>0..1 off an incident's id (0 for a row with none: the bench's).</summary>
        public static float Seed(int hit, int salt)
        {
            unchecked
            {
                uint h = (uint)hit * 2654435761u ^ (uint)(salt + 1) * 40503u;
                h ^= h >> 15; h *= 2246822519u; h ^= h >> 13;
                return (h % 10007u) / 10007f;
            }
        }

        static float Frac(float v) => v - Mathf.Floor(v);

        static void Pane(ref DamageLook.Look k, int i, float state, Vector4 at)
        {
            if (i == 0 && ByTouch && k.panes.x > 0f)
            {
                if (state > k.panes.x) Keep(ref k, k.panes.x, k.hitW, at.z); else Keep(ref k, state, at, k.hitW.z);
            }
            if (state <= k.panes[i]) return;
            k.panes[i] = state;
            if (i == 0) k.hitW = at; else if (i == 1) k.hitX = at; else if (i == 2) k.hitL = at; else k.hitT = at;
        }

        /// <summary>How many marks of earlier hits a windscreen shows beside its worst.</summary>
        public const int OldMarks = 3;

        /// <summary>
        /// A CRACK NEVER HEALS (12-25): the pane has one state, its worst, and a second hit took its place - the crack from the
        /// corner was gone when a stone, a brush or the roof left a star. Whichever of the two gives way stays beside it:
        /// w the way it runs, times 1 a chip, 2 a crack, 3 a crack from the edge. Not two of one incident; a fourth pushes out a chip.
        /// </summary>
        static void Keep(ref DamageLook.Look k, float state, Vector4 at, float other)
        {
            int lv = Level(state);
            if (lv == 0 || lv == 3 || at.z == other) return;
            float kind = lv == 4 ? 3f : lv;
            var m = new Vector4(at.x, at.y, at.z, at.w < 0f ? -kind : kind);
            int put = -1;
            for (int i = 0; i < OldMarks; i++)
            {
                var o = Old(k, i);
                if (o.w == 0f) { put = i; break; }
                if (o.z == m.z) { if (Mathf.Abs(o.w) >= kind) return; put = i; break; }
            }
            if (put < 0)
                for (int i = 0; i < OldMarks && put < 0; i++) if (Mathf.Abs(Old(k, i).w) < 1.5f && kind > 1.5f) put = i;
            if (put == 0) k.old0 = m; else if (put == 1) k.old1 = m; else if (put == 2) k.old2 = m;
        }

        public static Vector4 Old(in DamageLook.Look k, int i) => i == 0 ? k.old0 : i == 1 ? k.old1 : k.old2;
        /// <summary>An old mark's level (Level's numbers).</summary>
        public static int OldLevel(Vector4 m) => Mathf.Abs(m.w) > 2.5f ? 4 : Mathf.RoundToInt(Mathf.Abs(m.w));

        /// <summary>One row into the look's panes and wheels (DamageLook.Read,
        /// beside its own Fold). <paramref name="dv"/> the hit's delta-V (0
        /// unknown), <paramref name="hit"/> its incident.</summary>
        public static void Fold(ref DamageLook.Look k, string id, int stage, int zone, int side, int corner, float dv, int hit)
        {
            if (WheelScuff.Is(id))
            {
                int w = WheelScuff.CornerOf(id);
                if (!WheelScuff.On || w < 0) return;
                float a = Mathf.Clamp01(stage / 3f);
                if (a > k.rash[w]) { k.rash[w] = a; k.rashSeed[w] = Seed(hit, w + 11); }
                return;
            }
            if (!On || stage <= 0) return;
            float seed = Seed(hit, 0);
            if (id == DamageModel.GlassId || (id == DamageModel.PanelId && zone == DamageModel.ZRoof))
            {
                if (DamageSides.On && side != 0) RoofSide(ref k, stage, dv, seed, side);   // DAMAGE-1219: on the struck side
                else Roof(ref k, stage, dv, seed);
                return;
            }
            if (id != DamageModel.PanelId) return;
            if (DamageSides.On && zone == DamageModel.ZCorner) return;   // DAMAGE-1219: a wing struck at its wheel breaks no glass
            int z = zone;
            if (zone == DamageModel.ZCorner && corner >= 0) { z = corner < 2 ? DamageModel.ZFront : DamageModel.ZRear; side = corner % 2 == 0 ? -1 : 1; }
            if (ByTouch)
            {
                if (stage < 3) return;
                if (z == DamageModel.ZFront)
                {
                    if (dv > 0f && dv < CowlMps) return;        // the nose took it all: the cowl stands where it stood
                    float c = side != 0 ? side : seed < 0.5f ? -1f : 1f;
                    if (!k.frontGlass) k.edgeW = new Vector4(c, 0f, seed, -c);      // (Bars says whether the cowl went with it)
                    k.frontGlass = true;
                }
                else if (z == DamageModel.ZRear) { if (!k.rearGlass) k.edgeX = new Vector4(side * 0.5f, 0.3f, seed, 0f); k.rearGlass = true; }
                else if (z == DamageModel.ZSide)
                {
                    var struck = new Vector4(Mathf.Lerp(-0.6f, 0.6f, seed), 0.32f, seed, 0f);
                    if (side <= 0) Pane(ref k, 2, Shattered, struck);
                    if (side >= 0) Pane(ref k, 3, Shattered, struck);
                }
                return;
            }
            if (z == DamageModel.ZFront && stage >= 3)
            {
                // low on the struck side; the crack runs toward the far side
                float x = side != 0 ? side * 0.5f : Mathf.Lerp(-0.2f, 0.2f, seed);
                Pane(ref k, 0, Crack, new Vector4(x, 0.22f, seed, x > 0f ? -1f : 1f));
                k.frontGlass = true;
            }
            else if (z == DamageModel.ZRear && stage >= 3)
            {
                Pane(ref k, 1, Crazed, new Vector4(side * 0.5f, 0.22f, seed, 0f));
                k.rearGlass = true;
            }
            else if (z == DamageModel.ZSide && stage >= 2)
            {
                float st = stage >= 3 ? Shattered : Crazed;
                var at = new Vector4(Mathf.Lerp(-0.6f, 0.6f, seed), 0.32f, seed, 0f);
                if (side <= 0) Pane(ref k, 2, st, at);
                if (side >= 0) Pane(ref k, 3, st, at);
            }
        }

        static void Roof(ref DamageLook.Look k, int stage, float dv, float seed)
        {
            float x = Mathf.Lerp(-0.55f, 0.55f, seed);
            var at = new Vector4(x, Mathf.Lerp(0.5f, 0.8f, Frac(seed * 7.3f)), seed, x > 0f ? -1f : 1f);
            if (ByTouch)
            {
                // it rolled or came down on its roof: a star where it met the ground, a web with the roof crushed onto it;
                // the side it rolled over has lost its window, the others with the roof
                // (high on the pane but on it: the roof's edge stands at about 0.75 of this height, 12-25)
                at.y = Mathf.Lerp(0.48f, 0.62f, Frac(seed * 7.3f));
                if (stage >= 3) at = RoofCorner(x, seed);
                Pane(ref k, 0, stage >= 3 ? Web : dv > 0f && dv < ChipBelowMps && stage < 2 ? Chip : Crack, at);
                var top = new Vector4(Mathf.Lerp(-0.5f, 0.5f, Frac(seed * 3.1f)), 0.62f, seed, 0f);
                if (stage >= 3 || stage == 2 && x <= 0f) Pane(ref k, 2, Shattered, top);
                if (stage >= 3 || stage == 2 && x > 0f) Pane(ref k, 3, Shattered, top);
                if (stage >= 3) Pane(ref k, 1, Shattered, top);
                return;
            }
            Pane(ref k, 0, stage >= 2 ? Web : dv > 0f && dv < ChipBelowMps ? Chip : Crack, at);
            if (stage < 2) return;
            float st = stage >= 3 ? Shattered : Crazed;
            float sx = Mathf.Lerp(-0.5f, 0.5f, Frac(seed * 3.1f));
            Pane(ref k, 2, st, new Vector4(sx, 0.62f, seed, 0f));                       // struck near the roof rail
            Pane(ref k, 3, st, new Vector4(-sx, 0.62f, Frac(seed + 0.5f), 0f));
            Pane(ref k, 1, st, new Vector4(Mathf.Lerp(-0.4f, 0.4f, Frac(seed * 5.7f)), 0.6f, Frac(seed + 0.25f), 0f));
        }

        /// <summary>DAMAGE-1224: where a crushed roof breaks the windscreen: at the roof's own edge, by the pillar that came down with it.</summary>
        static Vector4 RoofCorner(float side, float seed) => new Vector4((side > 0f ? 1f : -1f) * Mathf.Lerp(0.84f, 1f, seed), 0.88f, seed, side > 0f ? -1f : 1f);

        /// <summary>DAMAGE-1219: a roof edge or a pillar struck on one side - the windscreen
        /// breaks from that side's upper corner, that side's glass crazes (stage 2) or shatters
        /// (3); the far side's glass and the rear glass only when the roof is crushed (3).</summary>
        static void RoofSide(ref DamageLook.Look k, int stage, float dv, float seed, int side)
        {
            float x = side * Mathf.Lerp(0.45f, 0.6f, seed);
            if (ByTouch)
            {
                // (a brush touched the glass there; harder, it is the pillar and the roof's edge that were struck)
                var near = new Vector4(x, Mathf.Lerp(0.48f, 0.62f, Frac(seed * 7.3f)), seed, side > 0 ? -1f : 1f);
                if (stage >= 3) Pane(ref k, 0, Web, RoofCorner(side, seed));
                else if (stage == 2) Pane(ref k, 0, Edge, new Vector4(side > 0 ? 1f : -1f, 1f, seed, side > 0 ? -1f : 1f));
                else Pane(ref k, 0, dv > 0f && dv < ChipBelowMps ? Chip : Crack, near);
                if (stage >= 2) Pane(ref k, side < 0 ? 2 : 3, Shattered, new Vector4(Mathf.Lerp(-0.5f, 0.5f, Frac(seed * 3.1f)), 0.62f, seed, 0f));
                if (stage >= 3) Pane(ref k, 1, Shattered, new Vector4(side * 0.4f, 0.6f, Frac(seed + 0.25f), 0f));
                return;
            }
            Pane(ref k, 0, stage >= 2 ? Web : dv > 0f && dv < ChipBelowMps ? Chip : Crack,
                 new Vector4(x, Mathf.Lerp(0.6f, 0.8f, Frac(seed * 7.3f)), seed, side > 0 ? -1f : 1f));
            if (stage < 2) return;
            float st = stage >= 3 ? Shattered : Crazed;
            Pane(ref k, side < 0 ? 2 : 3, st, new Vector4(Mathf.Lerp(-0.5f, 0.5f, Frac(seed * 3.1f)), 0.62f, seed, 0f));
            if (stage < 3) return;
            Pane(ref k, side < 0 ? 3 : 2, Crazed, new Vector4(Mathf.Lerp(-0.3f, 0.3f, Frac(seed * 2.3f)), 0.62f, Frac(seed + 0.5f), 0f));
            Pane(ref k, 1, Crazed, new Vector4(side * 0.4f, 0.6f, Frac(seed + 0.25f), 0f));
        }

        /// <summary>After every row: a bar pushed back (stage 2+) behind a
        /// crumpled end took the glass further.</summary>
        public static void Bars(ref DamageLook.Look k, bool frontBack, bool rearBack)
        {
            if (!On) return;
            if (ByTouch)
            {
                if (frontBack && k.frontGlass) Pane(ref k, 0, Edge, k.edgeW);
                if (rearBack && k.rearGlass) Pane(ref k, 1, Shattered, k.edgeX);
                return;
            }
            if (frontBack && k.frontGlass && k.panes.x < Web) k.panes.x = Web;
            if (rearBack && k.rearGlass && k.panes.y < Shattered) k.panes.y = Shattered;
        }

        /// <summary>
        /// The cabin a pane's holes show and the panes are placed by, in metres
        /// from the body box's centre: x the belt (the windscreen's foot) above
        /// it, y the front seat backs along it, z the roof above it.
        /// </summary>
        public static Vector4 Cabin(CarModelDef def, float stretchZ, Vector3 half)
        {
            float belt = DamageModel.BeltOf(def, half.y);
            float roof = def != null && def.roofY > 0.5f ? def.roofY - def.colliderCenter.y : half.y;
            roof = Mathf.Clamp(roof, belt + 0.25f, half.y + 0.3f);
            float cowl = def != null && Mathf.Abs(def.cowlZ) > 0.01f ? (def.cowlZ - def.colliderCenter.z) * Mathf.Max(0.5f, stretchZ) : half.z * 0.3f;
            return new Vector4(belt, cowl - 1.10f, roof, 0f);
        }

        static readonly int DarkId = Shader.PropertyToID("_PSXGlsDark"), ThinId = Shader.PropertyToID("_PSXGlsThin"),
            LinesId = Shader.PropertyToID("_PSXDmgLines"), EdgeId = Shader.PropertyToID("_PSXGlsEdge"),
            O0Id = Shader.PropertyToID("_PSXGlsO0"), O1Id = Shader.PropertyToID("_PSXGlsO1"), O2Id = Shader.PropertyToID("_PSXGlsO2");

        /// <summary>
        /// Damage round 3 (owner, 11-17: "The wavy lines when glass breaks also
        /// appear on the car body. I don't like them, but otherwise the
        /// deformation and cracked glass looks decent"): the body's two dark
        /// noise contours - the "cracked cover" lines on every face the hit met
        /// and the creases' dark line - are no longer drawn; the folds stay in
        /// the reflections and the light, the dents in the skin, the scrapes.
        /// PSX_DMG_NOWAVY=0: round 2's lines.
        /// </summary>
        public static bool NoWavyOn = System.Environment.GetEnvironmentVariable("PSX_DMG_NOWAVY") != "0";

        /// <summary>
        /// Damage round 3 ("dark trim above the belt line is read as glass and
        /// cracks"; round 2's sheet: a white sliver by the door mirror on crazed
        /// glass). The glass test is the sheet's dark colourless texels, and a
        /// thin dark line drawn on the paint - a mirror sail's outline, a
        /// pillar's trim line - passes it. Now a pixel with paint 3.5 cm away on
        /// two opposite sides (a strip under 7 cm across; a pane's own edge has
        /// paint on one side only) is not a pane. PSX_DMG_THINTRIM=0: round 2's
        /// test. (A door-mirror box rule was tried first and dropped: a raked
        /// FD or EG door glass runs ahead of its mirror, and that glass stayed whole.)
        /// </summary>
        public static bool ThinTrimOn = System.Environment.GetEnvironmentVariable("PSX_DMG_THINTRIM") != "0";

        /// <summary>PSX_DMG_SEATGLASS=0: round 2's cockpit, where only the windscreen breaks.</summary>
        public static bool SeatGlassOn = System.Environment.GetEnvironmentVariable("PSX_DMG_SEATGLASS") != "0";

        /// <summary>
        /// Damage round 3: one of the cockpit's own panes (PSX/CabinGlass
        /// _PSXBreak) from the shell's - x the state (0.5 crazed, 1 shattered),
        /// y the seed, z / w where it was struck as a share of the pane (u
        /// rearward on the door glass, toward the car's left on the rear).
        /// </summary>
        public static Vector4 CockpitPane(float state, Vector4 hit, bool rear)
        {
            if (!On || !SeatGlassOn || state < 0.1f) return Vector4.zero;
            float u = rear ? 0.5f - hit.x * 0.3f : 0.5f - hit.x * 0.33f;
            return new Vector4(state >= 0.75f ? Shattered : Crazed, hit.z, Mathf.Clamp(u, 0.15f, 0.85f), Mathf.Clamp(hit.y, 0.15f, 0.85f));
        }

        /// <summary>The panes into one renderer's block (DamageLook.WriteBlock).</summary>
        public static void Write(MaterialPropertyBlock b, DamageLook.Look now, bool on, Vector3 half, Vector4 cabin)
        {
            bool glass = on && On;
            b.SetFloat(OnId, glass ? 1f : 0f);
            // round 3: a hole shows the dark cabin, the cockpit model drawn into it (DamageCabin)
            Shader.SetGlobalFloat(DarkId, DamageCabin.On ? 1f : 0f);
            // round 3: no wavy contour lines on the body (PSXCarDamage.cginc _PSXDmgLines)
            Shader.SetGlobalFloat(LinesId, NoWavyOn ? 0f : 1f);
            // round 3: a thin dark strip in a pane is trim, not glass (PSXCarGlass.cginc _PSXGlsThin)
            Shader.SetGlobalFloat(ThinId, ThinTrimOn ? 1f : 0f);
            // DAMAGE-1224: the thin lines, and the crack from an edge (PSXCarGlass.cginc _PSXGlsEdge)
            Shader.SetGlobalFloat(EdgeId, ByTouch ? 1f : 0f);
            DamageSides.PushGlobal();   // DAMAGE-1219: the rim's rash (PSXCarGlass.cginc PSXWheelRash)
            if (!glass) return;
            float belt = cabin.x, seatZ = cabin.y, roof = cabin.z, gh = Mathf.Max(0.2f, roof - belt - 0.05f);
            b.SetVector(SId, now.panes);
            // (a crack from an edge starts just outside the glass: the shader shows it from where the pane begins)
            Vector4 At(Vector4 h, bool edge) => edge ? new Vector4(h.x * half.x * 0.80f, h.y < 0.5f ? belt - 0.03f : roof - 0.06f, h.z, h.w)
                : new Vector4(h.x * half.x * 0.6f, belt + h.y * gh, h.z, h.w);
            b.SetVector(WId, At(now.hitW, IsEdge(now.panes.x)));
            // what earlier hits left on it
            b.SetVector(O0Id, At(now.old0, OldLevel(now.old0) == 4));
            b.SetVector(O1Id, At(now.old1, OldLevel(now.old1) == 4));
            b.SetVector(O2Id, At(now.old2, OldLevel(now.old2) == 4));
            b.SetVector(XId, new Vector4(now.hitX.x * half.x * 0.6f, belt + now.hitX.y * gh, now.hitX.z, 0f));
            // a front door's glass: from the pillar by the cowl back to the seat backs
            b.SetVector(LId, new Vector4(seatZ + 0.55f + now.hitL.x * 0.3f, belt + now.hitL.y * gh, now.hitL.z, 0f));
            b.SetVector(TId, new Vector4(seatZ + 0.55f + now.hitT.x * 0.3f, belt + now.hitT.y * gh, now.hitT.z, 0f));
            b.SetVector(FId, new Vector4(belt, seatZ, roof, half.x));
        }

        // ================= the cockpit's windscreen =================
        /// <summary>The windscreen's state as a level: 0 whole, 1 a chip, 2 a crack, 3 a web, 4 cracked from its edge.</summary>
        public static int Level(float state) => IsEdge(state) ? 4 : state > 0.84f ? 3 : state > 0.5f ? 2 : state > 0.1f ? 1 : 0;

        /// <summary>How wide the cockpit's crack quad is for a level (m).</summary>
        public static float QuadMetres(int level) => level <= 1 ? 0.16f : level == 4 ? 1f : 1.1f;

        /// <summary>
        /// The windscreen's break as the driver sees it, on a square of
        /// <see cref="QuadMetres"/> centred on the strike: thin pale lines, the
        /// road plain between them (no pane goes opaque: a web's crushed centre
        /// is 7 cm). u runs to the car's right.
        /// </summary>
        public static Texture2D CockpitTexture(int level, float seed, float dir)
        {
            int S = level <= 1 ? 128 : 512;
            float m = QuadMetres(level), ppm = S / m;      // pixels per metre
            var px = new Color32[S * S];
            for (int i = 0; i < px.Length; i++) px[i] = new Color32(232, 240, 244, 0);
            var rng = new System.Random(1999 + Mathf.RoundToInt(seed * 9973f));
            float Rnd() => (float)rng.NextDouble();
            Vector2 c = new Vector2(S * 0.5f, S * 0.5f);
            void Dot(Vector2 p, byte a)
            {
                int x = Mathf.RoundToInt(p.x), y = Mathf.RoundToInt(p.y);
                if (x < 0 || y < 0 || x >= S || y >= S) return;
                int i = y * S + x;
                if (px[i].a < a) px[i].a = a;
            }
            // DAMAGE-1224: thin and uneven - a crack is hardly there until the light catches one stretch of it
            bool thin = ByTouch;
            float walked = 0f, off = seed * 53f;
            float Lit() => Mathf.Lerp(0.20f, 0.45f, Mathf.PerlinNoise(walked * 0.31f + off, 3.7f)) + 0.6f * Mathf.SmoothStep(0f, 1f, (Mathf.PerlinNoise(walked * 0.045f + off, 9.1f) - 0.56f) * 5f);
            void Line(Vector2 a, Vector2 b, byte alpha, float wide = 1f)
            {
                if (thin)
                {
                    float l = (b - a).magnitude;
                    int k = Mathf.Max(1, Mathf.CeilToInt(l * 1.5f));
                    Vector2 side = l > 1e-3f ? new Vector2(-(b - a).y, (b - a).x) / l : Vector2.zero;
                    for (int i = 0; i <= k; i++)
                    {
                        Vector2 p = Vector2.Lerp(a, b, i / (float)k);
                        float on = alpha * Lit();
                        Dot(p, (byte)Mathf.Min(255f, on));
                        Dot(p + side * 0.6f, (byte)(on * 0.22f));
                        walked += l / k;
                    }
                    return;
                }
                float len = (b - a).magnitude;
                int n = Mathf.Max(1, Mathf.CeilToInt(len * 1.5f));
                Vector2 nrm = len > 1e-3f ? new Vector2(-(b - a).y, (b - a).x) / len : Vector2.zero;
                for (int i = 0; i <= n; i++)
                {
                    Vector2 p = Vector2.Lerp(a, b, i / (float)n);
                    Dot(p, alpha);
                    Dot(p + nrm * 0.6f * wide, (byte)(alpha * 0.6f));
                    Dot(p - nrm * 0.6f * wide, (byte)(alpha * 0.6f));
                }
            }
            // a jagged run from a to b
            void Run(Vector2 a, Vector2 b, byte alpha, float jag)
            {
                int n = Mathf.Max(2, Mathf.RoundToInt((b - a).magnitude / (0.035f * ppm)));
                Vector2 d = (b - a) / n, nr = new Vector2(-d.y, d.x).normalized;
                Vector2 p = a;
                for (int i = 1; i <= n; i++)
                {
                    Vector2 q = a + d * i + nr * ((Rnd() - 0.5f) * jag * ppm * (i < n ? 1f : 0f));
                    Line(p, q, alpha);
                    p = q;
                }
            }
            void Disc(float r, byte alpha)
            {
                int ri = Mathf.CeilToInt(r);
                for (int y = -ri; y <= ri; y++)
                    for (int x = -ri; x <= ri; x++)
                    {
                        float dd = Mathf.Sqrt(x * x + y * y);
                        if (dd <= r) Dot(c + new Vector2(x, y), (byte)(alpha * Mathf.Clamp01(1.2f - dd / Mathf.Max(r, 1f))));
                    }
            }
            if (level == 4)
            {
                // from the pane's corner, this square's lower left one (DamageLook.PlaceBreak turns it to the corner it is): up, then across
                float h = Seed(Mathf.RoundToInt(seed * 9973f), 5), h2 = Seed(Mathf.RoundToInt(seed * 9973f), 6);
                void Sweep(float rise, float bend, float len, bool upward)
                {
                    Vector2 p = Vector2.zero;
                    int n = Mathf.RoundToInt(len / 0.02f);
                    for (int i = 1; i <= n; i++)
                    {
                        float u = len * i / n, v = rise * (1f - Mathf.Exp(-u / bend)) + 0.06f * u + (Mathf.PerlinNoise(u * 3.1f + off, upward ? 5f : 1f) - 0.5f) * 0.04f * Mathf.Clamp01(u * 3f);
                        Vector2 q = (upward ? new Vector2(v, u) : new Vector2(u, v)) * ppm;
                        Line(p, q, (byte)(230f * Mathf.Clamp01((len - u) / (0.3f * len) + 0.25f)));
                        p = q;
                    }
                }
                Sweep(Mathf.Lerp(0.15f, 0.30f, h), 0.28f, Mathf.Lerp(0.65f, 0.98f, h2), false);
                if (h2 > 0.45f) Sweep(0.24f, 0.30f, Mathf.Lerp(0.30f, 0.48f, h), true);
                return Done();
            }
            if (level == 3 && thin)
            {
                // the roof came down on it: from the same corner, long cracks across the pane, shorter ones along the roof's edge, a web close by
                c = Vector2.zero;
                for (int i = 0; i < 9; i++)
                {
                    float a = i < 4 ? Mathf.Lerp(1.38f, 0.16f, Mathf.Clamp01((i + 0.7f * Rnd() - 0.2f) / 3.4f)) : Mathf.Lerp(1.75f, 1.05f, Rnd());
                    float len = i < 4 ? Mathf.Lerp(0.45f, 1.05f, Rnd()) : Mathf.Lerp(0.14f, 0.38f, Rnd());
                    Vector2 o = i < 4 ? Vector2.zero : new Vector2(0.13f * (i - 3) + 0.07f * Rnd(), 0f) * ppm;
                    Run(o, o + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * len * ppm, 215, 0.02f);
                }
                const int M = 7;
                var far = new float[M];
                Vector2 Ray(int i) { float a = (i + 0.1f) / (M - 0.8f) * Mathf.PI * 0.5f; return new Vector2(Mathf.Cos(a), Mathf.Sin(a)); }
                for (int i = 0; i < M; i++) { far[i] = Mathf.Lerp(0.20f, 0.36f, Rnd()); Run(c, Ray(i) * far[i] * ppm, 205, 0.012f); }
                for (float r = 0.05f; r < 0.34f; r *= 1.42f)
                    for (int i = 0; i + 1 < M; i++)
                    {
                        float rr = r * Mathf.Pow(1.42f, 0.5f + (Rnd() - 0.5f) * 0.6f);
                        if (Rnd() > Mathf.Lerp(0.96f, 0.35f, rr / 0.34f) || rr > far[i] || rr > far[i + 1]) continue;
                        Line(Ray(i) * rr * ppm, Ray(i + 1) * rr * ppm, 190);
                    }
                Disc(0.035f * ppm, 200);
                return Done();
            }
            // the pit and its short legs (every level)
            Disc(0.011f * ppm, 235);
            for (int i = 0; i < 5; i++)
            {
                float a = (i + Rnd() * 0.6f) / 5f * Mathf.PI * 2f, len = Mathf.Lerp(0.03f, 0.062f, Rnd()) * ppm;
                Line(c, c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * len, 220);
            }
            Vector2 d1 = new Vector2(dir >= 0f ? 1f : -1f, 0.28f + 0.4f * Rnd()).normalized;
            if (level >= 2)
            {
                // the crack that runs: up and across, wandering
                Vector2 end = c + d1 * Mathf.Min(0.5f, 0.42f + 0.1f * Rnd()) * ppm;
                Run(c, end, 215, 0.03f);
                if (level == 2) Run(c, c + new Vector2(-d1.x * 0.5f, 0.9f).normalized * (0.14f + 0.12f * Rnd()) * ppm, 200, 0.012f);
            }
            if (level >= 3)
            {
                const int N = 15;
                const float R = 0.24f;
                var ang = new float[N];
                var len = new float[N];
                for (int i = 0; i < N; i++)
                {
                    ang[i] = (i + 0.5f + (Rnd() - 0.5f) * 0.55f) / N * Mathf.PI * 2f;
                    len[i] = (Rnd() > 0.78f ? Mathf.Lerp(1.5f, 2.1f, Rnd()) : Mathf.Lerp(0.7f, 1.1f, Rnd())) * R;
                    Run(c, c + new Vector2(Mathf.Cos(ang[i]), Mathf.Sin(ang[i])) * Mathf.Min(len[i], 0.52f) * ppm, 215, 0.012f);
                }
                // the rings: chords between neighbouring rays, closer and more of them near the strike
                for (float r = 0.028f; r < R; r *= 1.42f)
                    for (int i = 0; i < N; i++)
                    {
                        int j = (i + 1) % N;
                        float rr = r * Mathf.Pow(1.42f, 0.5f + (Rnd() - 0.5f) * 0.6f);
                        if (Rnd() > Mathf.Lerp(0.96f, 0.35f, rr / R) || rr > len[i] || rr > len[j]) continue;
                        Line(c + new Vector2(Mathf.Cos(ang[i]), Mathf.Sin(ang[i])) * rr * ppm,
                             c + new Vector2(Mathf.Cos(ang[j]), Mathf.Sin(ang[j])) * rr * ppm, 190);
                    }
                for (int i = 0; i < 34; i++)
                {
                    float a = (i + Rnd()) / 34f * Mathf.PI * 2f;
                    Line(c, c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (0.05f + 0.07f * Rnd()) * ppm, 170);
                }
                Disc(0.035f * ppm, 200);   // crushed white, 7 cm: the only part that hides the road
            }
            return Done();

            Texture2D Done()
            {
                var tex = new Texture2D(S, S, TextureFormat.RGBA32, true)
                {
                    name = "GlassBreak" + level, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear,
                    hideFlags = HideFlags.HideAndDontSave,
                };
                tex.SetPixels32(px);
                tex.Apply(true);
                return tex;
            }
        }
    }
}
