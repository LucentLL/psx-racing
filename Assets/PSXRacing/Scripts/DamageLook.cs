using System.Collections.Generic;
using UnityEngine;
using PSXRacing.LifeSim;

namespace PSXRacing
{
    /// <summary>
    /// R1a PART 2a "THE CAR SHOWS THE HIT" (2026-11-13). What the career car's
    /// damage rows look like, read every fifth of a second from the rows the car
    /// came out with (OwnedCar.faults, hidden or found) and the rows this drive's
    /// incidents wrote so far (DamageLedger.incidents) - nothing new is saved:
    ///   LAMPS  a lamp_out row puts that lamp out: the headlamp (front) or tail
    ///          lamp (rear) on the row's side gives no light, no beam and no lens
    ///          sprite (CarLights.SetLampOut), and on a lamp-map body its lens goes
    ///          dark and its glow out (PSX/CarPaint _PSXLampOut). No label.
    ///   BODY   panel_damage per zone and side (stage 1 a scrape / cracked cover,
    ///          2 a dent, 3 crumpled), bumper_bar (hidden: it only deepens a zone
    ///          whose cover already shows), roof_glass (1 cracked glass, 2 a dented
    ///          roof, 3 crushed): per renderer on PSX/CarPaint (PSXCarDamage.cginc),
    ///          MaterialPropertyBlock, the PaintGloss pattern - never on AI or traffic.
    ///   STEAM  a radiator_leak row with a hot engine: wisps from under the bonnet
    ///          (a weep), a hard plume (a holed core). One small ParticleSystem on
    ///          this car, made the first time it applies and emitting only while it does.
    ///   SRS    a srs_deployed row (SrsBag below): a limp bag on the steering wheel
    ///          and, on a dual-bag car, one over the passenger's dash, in the cockpit.
    /// Switches: PSX_FAULT_LOOK=0 = none of it (the base); PSX_FAULT_LAMPS=0,
    /// PSX_FAULT_BODY=0, PSX_FAULT_STEAM=0 one look each; PSX_FAULT_SRS=0 = no bag
    /// fires (no row, no look); PSX_FAULT_CRUSH=0 = no crush-order rows (SrsBag.CrushOrder).
    /// </summary>
    [DefaultExecutionOrder(900)]
    public sealed class DamageLook : MonoBehaviour
    {
        static bool Env(string k) => System.Environment.GetEnvironmentVariable(k) != "0";
        public static bool On = Env("PSX_FAULT_LOOK");
        public static bool LampsOn = Env("PSX_FAULT_LAMPS");
        public static bool BodyOn = Env("PSX_FAULT_BODY");
        public static bool SteamOn = Env("PSX_FAULT_STEAM");
        public static bool SrsOn = Env("PSX_FAULT_SRS");
        /// <summary>Fix pass 1 (owner 11-14: "the windows and side mirrors keep
        /// alternating between different states of damage while driving
        /// normally"): each renderer's frame against the body box is taken at
        /// the shell's REST pose. CarBodyLean leans the shell every frame while
        /// the box stays on the chassis, so a frame taken mid-lean (every push:
        /// each 2 s and each new incident) slid the masks' beltline and roof
        /// edges over the glass and the mirrors, one lean to the next.
        /// PSX_FAULT_LOOKREST=0: the frame as the shell leans at the push.</summary>
        public static bool RestOn = Env("PSX_FAULT_LOOKREST");
        /// <summary>VIEW-1220 (owner, PC133: "when watching replays, cars start the replay with the damage that
        /// the car finished the race with"): the replay of this drive shows the car as it was at the replay's
        /// moment - each dent, pane, lamp, rim and bag from the instant it was struck (Incident.t0), the rows the
        /// car came out with from the start. PSX_REPLAY_DAMAGE=0 / LAB OLD: the finished car throughout.</summary>
        public static bool ReplayInTime = Env("PSX_REPLAY_DAMAGE");
        bool wasInReplay;
        /// <summary>The car as it came out for this drive: what a replay starts from. A copy, for the booking at the finish line
        /// (DamageBank) raises the car's own rows and puts the race's hits into its history, and from then on every replay
        /// began with them (owner, 2026-12-30, PC148B: "In replays, cars start race with damage that they ended the race with.").</summary>
        OwnedCar before;
        /// <summary>The replay's moment of this drive is on the screen and this car came out as this (null: neither).</summary>
        public OwnedCar InReplayFrom => before != null && ReplayInTime && (tape != null || RaceReplay.DriveClock(out _)) ? before : null;
        /// <summary>This car is on a tape (<see cref="TapeHits"/>): what it came out in and what hit it are the tape's, whatever stands at home today.</summary>
        TapeHits.Car tape;

        /// <summary>Steam: a weeping core from this hot, a holed one from this.</summary>
        public const float WeepSteamC = 98f, HoleSteamC = 85f;

        CarController car;
        CarBody body;
        CarLights lights;
        EngineTemp temp;
        DamageLedger ledger;
        string carId = "";
        readonly List<CarFault> carried = new List<CarFault>();

        /// <summary>What the car shows now (absolute, rebuilt each read).</summary>
        public struct Look
        {
            /// <summary>Front, rear, left, right: 0 clean .. 1 crumpled.</summary>
            public Vector4 zones;
            public float roof, biasF, biasR;
            /// <summary>Bits: 1 head L, 2 head R, 4 tail L, 8 tail R.</summary>
            public int lampOut;
            /// <summary>The same bits: its glass is broken and it still lights (VisualOnly). Never a bit of lampOut.</summary>
            public int lampGlass;
            public int bags, radStage;
            /// <summary>Damage round 2 (DamageGlass): the panes - windscreen (1/3 a
            /// chip, 2/3 a crack, 1 a web), rear, left, right (tempered: 0.5
            /// crazed, 1 shattered) - and where each was struck (x across or
            /// along -1..1, y up 0..1, z seed, w the way a crack runs).</summary>
            public Vector4 panes, hitW, hitX, hitL, hitT;
            /// <summary>Damage round 2 (WheelScuff): each wheel's rash (FL, FR,
            /// RL, RR: 1/3, 2/3, 1) and its seed.</summary>
            public Vector4 rash, rashSeed;
            public bool frontGlass, rearGlass;
            /// <summary>DAMAGE-1224: where the windscreen would crack from its edge, where the rear glass would go (DamageGlass.Bars).</summary>
            public Vector4 edgeW, edgeX;
            /// <summary>DAMAGE-1224: what earlier hits left on the windscreen (DamageGlass.Keep), w 0 = none.</summary>
            public Vector4 old0, old1, old2;
            /// <summary>DAMAGE-1219 (DamageSides): the side the roof and glass were struck on
            /// (-1 left, 1 right, 0 both or square from above; the roof dent leans to it).</summary>
            public float roofSide;
            public bool roofAny;
            public bool Any => zones != Vector4.zero || roof > 0f || (lampOut | lampGlass) != 0 || panes != Vector4.zero;
        }
        public Look Now;
        Look pushed;
        bool pushedOnce;
        float nextRead, nextPush;
        readonly List<Renderer> rends = new List<Renderer>();
        static MaterialPropertyBlock block;

        /// <summary>The career car's look, armed with its ledger (DamageLedger.Arm).</summary>
        public static void Attach(CarController car, DamageLedger L) => Attach(car, L, false);

        /// <summary><paramref name="bodyOnly"/>: the arcade's VISUAL ONLY
        /// (ArcadeDamage) - the dented panels and the broken glass, never a
        /// lamp out, steam or a bag.</summary>
        public static void Attach(CarController car, DamageLedger L, bool bodyOnly)
        {
            if (!On || car == null) return;
            var look = car.GetComponent<DamageLook>();
            if (look == null) look = car.gameObject.AddComponent<DamageLook>();
            look.bodyOnly = bodyOnly;
            look.Bind(car, L);
        }

        /// <summary>A car on a tape: its book was filled from there, and the tape's clock turns it.</summary>
        internal static void Attach(CarController car, DamageLedger L, TapeHits.Car on)
        {
            if (!On || car == null) return;
            var look = car.GetComponent<DamageLook>();
            if (look == null) look = car.gameObject.AddComponent<DamageLook>();
            look.tape = on;
            look.bodyOnly = on.bodyOnly;
            look.Bind(car, L);
            look.heat.AddRange(on.heat);
        }

        /// <summary>What this car shows and since when, for the tape of the race (the drive's own lists: TapeHits.Take copies them).</summary>
        internal void ForTape(TapeHits.Car into)
        {
            into.before = TapeHits.Seen(before);
            into.seed = Seed(carId); into.bodyOnly = bodyOnly;
            if (ledger != null) into.hits.AddRange(ledger.incidents);
            into.heat.AddRange(heat);
            if (body != null) CrashDebris.Flown(body.bodyFilter, into.flights);
        }

        /// <summary>The copy a replay starts from. Asked again in the same drive after a booking, the one from before it stands.</summary>
        static OwnedCar CameOut(OwnedCar owned, DamageLedger L, DamageLedger was, OwnedCar kept)
        {
            if (owned == null) return null;
            if (kept != null && L == was && L != null && owned.history != null)
                foreach (var i in L.incidents)
                    if (owned.history.Exists(e => e != null && e.hitId == i.hitId)) return kept;
            return JsonUtility.FromJson<OwnedCar>(JsonUtility.ToJson(owned));
        }

        /// <summary>The arcade's VISUAL ONLY: the body alone.</summary>
        public bool bodyOnly;

        void Bind(CarController c, DamageLedger L)
        {
            car = c;
            var last = ledger;
            ledger = L;
            if (L != last) { heat.Clear(); nextHeat = 0f; }
            body = c.GetComponent<CarBody>();
            if (body != null) CrashBody.Warm(body.Def);   // DAMAGE-1224
            CrashGlass.Warm(car);
            // (its hood may spring open at any speed: the engine is there before it does; CarPartsDrive keeps it)
            if (CrashShape.On && body != null) CarEngineBay.Preload(body.bodyFilter, body.Def);
            lights = c.GetComponentInChildren<CarLights>(true);
            temp = c.GetComponent<EngineTemp>();
            carId = L != null ? L.CarId : "";
            carried.Clear();
            var s = LifeSimManager.State;
            var owned = tape != null ? tape.before : s != null && !string.IsNullOrEmpty(carId) ? s.FindCar(carId) : null;
            if (owned != null && owned.faults != null)
                foreach (var f in owned.faults) if (f != null) carried.Add(f);
            before = tape != null ? owned : CameOut(owned, L, last, before);
            nextRead = 0f;
            pushedOnce = false;
        }

        /// <summary>
        /// Fix pass 1 (the debug bench): the car's rows changed under a drive -
        /// re-read them now, take off the bags and the crack that no longer
        /// stand, stop the steam, and push the body and the lamps at once.
        /// </summary>
        public static void Refresh(CarController car)
        {
            var look = car != null ? car.GetComponent<DamageLook>() : null;
            if (look == null || look.car == null) return;
            look.Bind(look.car, look.ledger);
            look.Now = Read(look.carried, look.ledger);
            if (!LampsOn) look.Now.lampOut = look.Now.lampGlass = 0;
            if (!BodyOn) { look.Now.zones = Vector4.zero; look.Now.roof = 0f; look.Now.panes = Vector4.zero; }
            if (!SrsOn) look.Now.bags = 0;
            if (look.Now.bags == 0 && look.bagsPlaced > 0) look.TakeBagsBack();
            if ((DamageGlass.On ? DamageGlass.Level(look.Now.panes.x) == 0 : look.Now.roof <= 0f) && look.crack != null)
            {
                look.DropCrack();
                look.crackLevel = 0;
            }
            if (look.Now.radStage == 0 && look.steam != null)
            {
                var em = look.steam.emission;
                em.rateOverTime = 0f;
                look.steam.Clear();
            }
            look.bentSig = -1; look.Bend(float.PositiveInfinity);
            look.Push();
            look.nextRead = Time.time + 0.2f;
            look.nextPush = Time.time + 2f;
        }

        /// <summary>The bags off the wheel and the dash (the bench's repair; a replay before they fired).</summary>
        void TakeBagsBack()
        {
            foreach (var t in car.GetComponentsInChildren<Transform>(true))
                if (t != null && t.name.StartsWith("SRS_")) DestroyNow(t.gameObject);
            bagsPlaced = 0;
            var ci = car.GetComponentInChildren<CockpitInterior>(true);
            if (ci != null) ci.CollectRenderers();
        }

        static void DestroyNow(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Destroy(o); else DestroyImmediate(o);
        }

        // ================= the rows -> the look =================
        static void Fold(ref Look k, string id, int stage, int zone, int side, int corner, float mag, bool look)
        {
            float a = Mathf.Clamp01(stage / 3f);
            if (id == DamageModel.PanelId)
            {
                int z = zone;
                if (zone == DamageModel.ZCorner && corner >= 0) { z = corner < 2 ? DamageModel.ZFront : DamageModel.ZRear; side = corner % 2 == 0 ? -1 : 1; }
                if (z == DamageModel.ZFront) { if (a >= k.zones.x) k.biasF = side; k.zones.x = Mathf.Max(k.zones.x, a); }
                else if (z == DamageModel.ZRear) { if (a >= k.zones.y) k.biasR = side; k.zones.y = Mathf.Max(k.zones.y, a); }
                else if (z == DamageModel.ZSide) { if (side <= 0) k.zones.z = Mathf.Max(k.zones.z, a); if (side >= 0) k.zones.w = Mathf.Max(k.zones.w, a); }
                else if (z == DamageModel.ZRoof) { k.roof = Mathf.Max(k.roof, a); RoofSide(ref k, side); }
            }
            else if (id == DamageModel.GlassId) { k.roof = Mathf.Max(k.roof, a); RoofSide(ref k, side); }
            else if (id == DamageModel.LampId)
            {
                int bit = (zone == DamageModel.ZRear ? 4 : 1) << (side > 0 ? 1 : 0);
                if (zone != DamageModel.ZFront && zone != DamageModel.ZRear) return;
                if (look) k.lampGlass |= bit; else k.lampOut |= bit;
            }
            else if (id == DamageModel.RadiatorId) k.radStage = Mathf.Max(k.radStage, stage);
            else if (id == SrsBag.Id) k.bags = Mathf.Max(k.bags, Mathf.Max(1, Mathf.RoundToInt(mag)));
        }

        /// <summary>DAMAGE-1219: the roof dent leans to the side it was struck on; both sides (or square) = level.</summary>
        static void RoofSide(ref Look k, int side)
        {
            if (!DamageSides.On) return;
            if (!k.roofAny) { k.roofAny = true; k.roofSide = side; }
            else if (k.roofSide != side) k.roofSide = 0f;
        }

        /// <summary>The look of a set of rows: the car's own, then this drive's.</summary>
        public static Look Read(List<CarFault> rows, DamageLedger L) => Read(rows, L, float.PositiveInfinity);

        /// <summary>VIEW-1220: the look as it stood at game time <paramref name="upTo"/> - the car's own rows
        /// (it came out with them) and this drive's incidents struck by then (Incident.t0).</summary>
        public static Look Read(List<CarFault> rows, DamageLedger L, float upTo) => Read(rows, L != null ? L.incidents : null, upTo);

        /// <summary>DAMAGE-1224: the same from a list of incidents (a traffic car's own book, CrashTraffic).</summary>
        public static Look Read(List<CarFault> rows, List<Incident> incidents, float upTo)
        {
            var k = new Look();
            bool barF = false, barR = false, barF2 = false, barR2 = false;
            if (rows != null)
                foreach (var f in rows)
                {
                    if (f == null) continue;
                    // (life148, EventGap: beaten straight for one race: the bar stands where it should, the lamp is lit, the metal is
                    // less deep)
                    if (f.patched && f.id == DamageModel.BarId) continue;
                    if (f.id == DamageModel.BarId)
                    {
                        barF |= f.zone1 == DamageModel.ZFront; barR |= f.zone1 == DamageModel.ZRear;
                        barF2 |= f.zone1 == DamageModel.ZFront && f.stage >= 2f; barR2 |= f.zone1 == DamageModel.ZRear && f.stage >= 2f;
                        continue;
                    }
                    string id = VisualOnly.BaseOf(f.id);
                    if (f.bar > 0 && !f.patched) Behind(f.zone1, f.bar, ref barF, ref barR, ref barF2, ref barR2);
                    int stage = Mathf.RoundToInt(f.stage);
                    Fold(ref k, id, f.patched && stage > 1 && id == DamageModel.PanelId ? stage - 1 : stage, f.zone1, f.hitSide, f.corner1 - 1, f.mag, VisualOnly.Is(f.id) || f.patched);
                    if (f.glassWas != null && DamageGlass.ByTouch)
                        foreach (var g in f.glassWas) if (g != null) DamageGlass.Fold(ref k, id, g.stage, f.zone1, g.side, -1, g.dv, g.hitId);
                    DamageGlass.Fold(ref k, id, Mathf.RoundToInt(f.stage), f.zone1, f.hitSide, f.corner1 - 1, f.hitMps, f.hitId);
                }
            if (incidents != null)
                foreach (var inc in incidents)
                {
                    if (inc.t0 > upTo) continue;
                    foreach (var r in inc.outcome.rows)
                    {
                        if (r.id == DamageModel.BarId)
                        {
                            barF |= r.zone == DamageModel.ZFront; barR |= r.zone == DamageModel.ZRear;
                            barF2 |= r.zone == DamageModel.ZFront && r.stage >= 2; barR2 |= r.zone == DamageModel.ZRear && r.stage >= 2;
                            continue;
                        }
                        string id = VisualOnly.BaseOf(r.id);
                        if (r.bar > 0) Behind(r.zone, r.bar, ref barF, ref barR, ref barF2, ref barR2);
                        Fold(ref k, id, r.stage, r.zone, r.side, r.corner, r.mag, VisualOnly.Is(r.id));
                        DamageGlass.Fold(ref k, id, r.stage, r.zone, r.side, r.corner, inc.dv, inc.hitId);
                    }
                }
            DamageGlass.Bars(ref k, barF2, barR2);   // round 2: a bar pushed back took the glass further
            // a crushed bar is hidden: it only lets a cover that already shows sit deeper
            if (barF && k.zones.x > 0f) k.zones.x = Mathf.Min(1f, k.zones.x + 0.12f);
            if (barR && k.zones.y > 0f) k.zones.y = Mathf.Min(1f, k.zones.y + 0.12f);
            k.lampGlass &= ~k.lampOut;      // (dark is dark)
            return k;
        }

        /// <summary>VisualOnly: the bar behind a cover that was struck for its look alone, read as its own row would be.</summary>
        static void Behind(int zone, int bar, ref bool barF, ref bool barR, ref bool barF2, ref bool barR2)
        {
            barF |= zone == DamageModel.ZFront; barR |= zone == DamageModel.ZRear;
            barF2 |= zone == DamageModel.ZFront && bar >= 2; barR2 |= zone == DamageModel.ZRear && bar >= 2;
        }

        void Update()
        {
            if (car == null) return;
            float now = Time.time;
            // VIEW-1220: while the replay of this drive plays, the car shows what it had at the replay's moment,
            // read every frame (the replay seeks, rewinds and pauses; a 0.2 s cadence on the scaled clock would lag
            // or stall), and what no longer stands (a bag, the windscreen's break) is taken back.
            float upTo = float.PositiveInfinity;
            bool inReplay = ReplayInTime && RaceReplay.DriveClock(out upTo);
            if (crackWait && paneCi != null && paneCi.Current.scale > 0f) { crackWait = false; nextRead = nextCrackTry = 0f; }   // the cockpit was opened: its crack at once
            if (!inReplay) upTo = tape != null && ReplayInTime ? float.NegativeInfinity : float.PositiveInfinity;      // (the deck has not begun: as it came out)
            bool turned = inReplay != wasInReplay;
            if (turned) { wasInReplay = inReplay; nextRead = nextCrackTry = nextBagTry = 0f; }
            int shape = (ledger != null ? ledger.ShapeVersion : 0) + CrashShape.Flips * 1000;   // DAMAGE-1224: a new dent shows at once
            if (shape != seenShape && !(CrashShape.On && CrashCost.Full(ref held))) { seenShape = shape; nextRead = 0f; }
            if (inReplay || now >= nextRead)
            {
                nextRead = now + 0.2f;
                Vector4 had = Now.panes;
                Now = Read(inReplay && before != null ? before.faults : carried, ledger, upTo);
                if (!LampsOn) Now.lampOut = Now.lampGlass = 0;
                if (!BodyOn) { Now.zones = Vector4.zero; Now.roof = 0f; Now.panes = Vector4.zero; }
                if (!SrsOn) Now.bags = 0;
                if (bodyOnly) { Now.lampGlass |= Now.lampOut; Now.lampOut = 0; Now.bags = 0; Now.radStage = 0; }
                bool changed = !pushedOnce || !Same(Now, pushed);
                if (Bend(upTo)) changed = true;
                if (DamageGlass.ByTouch && pushedOnce && !inReplay && !turned && tape == null && Now.panes != had) CrashGlass.Gone(car.transform, car.GetComponent<CarBody>()?.Def, had, Now.panes);
                if (changed || now >= nextPush) { Push(); nextPush = now + 2f; }
                if (Now.bags > 0 && bagsPlaced == 0) PlaceBags();
                else if (inReplay && Now.bags == 0 && bagsPlaced > 0) TakeBagsBack();
                if (BodyOn && DamageGlass.On)
                {
                    // round 2: the windscreen's own break, where it was struck
                    int lvl = DamageGlass.Level(Now.panes.x);
                    if (lvl != crackLevel || lvl > 0 && (CrackLost || !SameOld(Now, crackFor))) PlaceBreak(lvl);
                    // round 3: the side and rear glass from the seat too
                    CockpitPanes();
                }
                else if (BodyOn && Now.roof > 0f && crack == null) PlaceCrack();
            }
            Steam(inReplay, upTo);
        }

        /// <summary>For what is tried again after a moment: a paused replay holds the game's clock (Time.time), and the bag or the
        /// crack it was paused on would never come.</summary>
        float TryClock => wasInReplay ? Time.unscaledTime : Time.time;
        float TryAgain => wasInReplay ? 0.1f : 0.5f;

        // ---- DAMAGE-1224 (CrashShape, LAB "crashbody"): the body's own shape
        int seenShape, bentSig, held;
        bool bentShown;
        readonly List<Dent> dents = new List<Dent>();

        /// <summary>The car's dents as they stand at <paramref name="upTo"/>; true when they changed.</summary>
        bool Bend(float upTo)
        {
            if (!CrashShape.On && bentSig == 0) return false;
            var s = LifeSimManager.State;
            var owned = wasInReplay || tape != null ? before : s != null && !string.IsNullOrEmpty(carId) ? s.FindCar(carId) : null;
            var bx = body != null ? body.box : null;
            CrashShape.DentsOf(owned, ledger != null ? ledger.incidents : null, upTo, bx != null ? bx.size * 0.5f : new Vector3(0.9f, 0.65f, 2.2f), dents);
            if (!BodyOn) dents.Clear();
            int sig = dents.Count == 0 ? 0 : CrashBody.Signature(dents);
            if (sig == bentSig) return false;
            bentSig = sig;
            return true;
        }

        static bool SameOld(Look a, Look b) => a.old0 == b.old0 && a.old1 == b.old1 && a.old2 == b.old2;

        static bool Same(Look a, Look b) =>
            a.zones == b.zones && a.roof == b.roof && a.biasF == b.biasF && a.biasR == b.biasR && a.lampOut == b.lampOut && a.lampGlass == b.lampGlass &&
            a.panes == b.panes && a.hitW == b.hitW && a.hitX == b.hitX && a.hitL == b.hitL && a.hitT == b.hitT && SameOld(a, b) &&
            a.rash == b.rash && a.rashSeed == b.rashSeed && a.roofSide == b.roofSide;

        // ================= the body and the lenses (PSX/CarPaint) =================
        public static readonly int OnId = Shader.PropertyToID("_PSXDmgOn"), AId = Shader.PropertyToID("_PSXDmgA"),
            BId = Shader.PropertyToID("_PSXDmgB"), FId = Shader.PropertyToID("_PSXDmgF"), RId = Shader.PropertyToID("_PSXDmgR"),
            UId = Shader.PropertyToID("_PSXDmgU"), CId = Shader.PropertyToID("_PSXDmgC"), LampOutId = Shader.PropertyToID("_PSXLampOut");

        void Push()
        {
            pushed = Now;
            pushedOnce = true;
            if (lights != null) lights.SetLampOut(Now.lampOut);
            PaintGloss.Collect(car.transform, rends);
            if (rends.Count == 0) return;
            var bx = body != null && body.box != null ? body.box : car.GetComponent<BoxCollider>();
            Transform bt = bx != null ? bx.transform : car.transform;
            Vector3 cW = bx != null ? bt.TransformPoint(bx.center) : bt.position;
            Vector3 ls = bt.lossyScale;
            Vector3 half = bx != null ? Vector3.Scale(bx.size * 0.5f, new Vector3(Mathf.Abs(ls.x), Mathf.Abs(ls.y), Mathf.Abs(ls.z)))
                                      : new Vector3(0.9f, 0.65f, 2.2f);
            half = Vector3.Max(half, Vector3.one * 0.1f);
            float seed = tape != null ? tape.seed : Seed(carId);
            bool any = Now.Any;
            Vector4 cabin = DamageGlass.Cabin(body != null ? body.Def : null, body != null && body.Def != null ? body.Fit.sz : 1f, half);
            // the shell as it rests on the chassis (CarBodyLean's lean taken out)
            Transform root = RestOn && body != null && body.bodyRoot != null && body.bodyRoot.parent != null ? body.bodyRoot : null;
            Matrix4x4 restM = Matrix4x4.identity;
            Quaternion restQ = Quaternion.identity;
            if (root != null)
            {
                var def = body.Def;
                var restRot = Quaternion.Euler(0f, def != null ? def.bodyYaw : 0f, 0f);
                restM = root.parent.localToWorldMatrix * Matrix4x4.TRS(body.SeatPosition, restRot, root.localScale) * root.worldToLocalMatrix;
                restQ = root.parent.rotation * restRot * Quaternion.Inverse(root.rotation);
            }
            foreach (var r in rends)
            {
                if (r == null) continue;
                int wi = -1;
                if (body != null && body.wheelRenderers != null)
                    for (int q = 0; q < body.wheelRenderers.Length && q < 4; q++) if (body.wheelRenderers[q] == r) wi = q;
                bool wheel = wi >= 0;
                var m = r.sharedMaterial;
                if (m != null && m.HasProperty("_Dull") && m.GetFloat("_Dull") > 0.5f) wheel = true;
                var t = r.transform;
                bool onShell = root != null && t.IsChildOf(root);
                Matrix4x4 lw = onShell ? restM * t.localToWorldMatrix : t.localToWorldMatrix;
                WriteBlock(r, Now, any && !wheel, lw, onShell ? restQ * t.rotation : t.rotation, cW, half,
                           bt.forward, bt.right, bt.up, seed, cabin, body != null ? body.Def : null);
                // round 2: this wheel's rash (the block turns with the wheel)
                if (wi >= 0) WheelScuff.Write(r, Now.rash[wi], Now.rashSeed[wi], car.WheelRadiusOf(wi));
            }
            // DAMAGE-1224: the bent body (the shared mesh while there is no dent); rest pose, as the blocks above
            if ((CrashShape.On || dents.Count > 0 || bentShown) && body != null && body.bodyFilter != null && bx != null)
            {
                Matrix4x4 bl = body.bodyFilter.transform.localToWorldMatrix;
                CrashBody.Apply(body.bodyFilter, CrashShape.ToBox(bt, bx.center, root != null ? restM * bl : bl), dents, tape != null ? tape.before != null : ledger != null && (ledger.Acts || ledger.Banks || bodyOnly && car.GetComponent<AIDriver>() == null), false, body.Def);
                bentShown = dents.Count > 0;
            }
            // round 3: the cockpit model through a shattered pane (DamageCabin)
            DamageCabin.ForCar(car, body, Now);
        }

        /// <summary>The dents' noise seed of a car (its owned id), the same in
        /// the drive and in every view of it (DamageView).</summary>
        public static float Seed(string carId) => Mathf.Abs((carId ?? "").GetHashCode() % 1000) * 0.0137f;

        /// <summary>
        /// One renderer's block on PSX/CarPaint (PSXCarDamage.cginc): the look,
        /// and the body box - its centre <paramref name="cW"/> and half extents
        /// in the world, its axes - in the renderer's own frame
        /// (<paramref name="lw"/> / <paramref name="rot"/>: its object-to-world
        /// and rotation, at rest on a leaning shell). The drive's Push and every
        /// display model (DamageView) write through here: one look, one path.
        /// Keeps what other writers put in the block (gloss, arches, lamps).
        /// </summary>
        public static void WriteBlock(Renderer r, Look now, bool on, Matrix4x4 lw, Quaternion rot, Vector3 cW,
                                      Vector3 half, Vector3 fwdW, Vector3 rightW, Vector3 upW, float seed, Vector4 cabin = default,
                                      CarModelDef def = null)
        {
            if (r == null) return;
            if (block == null) block = new MaterialPropertyBlock();
            BlockVersion++;   // round 3: DamageCabin's hole companions copy the body's block when it changes
            Quaternion inv = Quaternion.Inverse(rot);
            var axis = new Vector3(((Vector3)lw.GetColumn(0)).magnitude, ((Vector3)lw.GetColumn(1)).magnitude, ((Vector3)lw.GetColumn(2)).magnitude);
            Vector3 cB = Vector3.Scale(lw.inverse.MultiplyPoint3x4(cW), axis);
            Vector3 f = inv * fwdW, rt = inv * rightW, up = inv * upW;
            r.GetPropertyBlock(block);
            block.SetFloat(OnId, on ? 1f : 0f);
            block.SetVector(AId, now.zones);
            block.SetVector(BId, new Vector4(now.roof, now.biasF, now.biasR, seed));
            block.SetVector(FId, new Vector4(f.x, f.y, f.z, 1f / half.z));
            block.SetVector(RId, new Vector4(rt.x, rt.y, rt.z, 1f / half.x));
            block.SetVector(UId, new Vector4(up.x, up.y, up.z, 1f / half.y));
            block.SetVector(CId, new Vector4(cB.x, cB.y, cB.z, now.roofSide));   // w: DAMAGE-1219 the roof's struck side
            block.SetVector(LampOutId, new Vector4(LampState(now, 1), LampState(now, 2), LampState(now, 4), LampState(now, 8)));
            DamageGlass.Write(block, now, on, half, cabin == default ? DamageGlass.Cabin(null, 1f, half) : cabin);   // round 2: the panes
            r.SetPropertyBlock(block);
        }

        /// <summary>One lamp as the shader reads it: 1 broken and dark, <see cref="LampLit"/> broken glass over a lamp that still
        /// lights (PSXCarDamage.cginc: the glass is broken above 0, the light goes out above a half), 0 whole.</summary>
        static float LampState(in Look k, int bit) => (k.lampOut & bit) != 0 ? 1f : (k.lampGlass & bit) != 0 ? LampLit : 0f;
        public const float LampLit = 0.5f;

        /// <summary>Counts every block written (DamageCabin copies a holed
        /// body's block onto its hole companions when this moves).</summary>
        public static int BlockVersion;

        // ================= steam =================
        ParticleSystem steam;
        bool steamFailed;
        /// <summary>How warm the engine was while its radiator leaked, twice a second (coolant below 0: it stood still): a replay
        /// has the engine's own clock switched off, so it steamed at no moment.</summary>
        public struct Warm { public float t, celsius, coolant; }
        readonly List<Warm> heat = new List<Warm>();
        float nextHeat;

        bool Boils(bool inReplay, float upTo, out float celsius, out float coolant)
        {
            celsius = coolant = 0f;
            if (!SteamOn || Now.radStage <= 0) return false;
            if (inReplay)
            {
                if (heat.Count == 0) return false;
                int lo = 0, hi = heat.Count - 1;      // (the last one noted by then; the first stands for the moment before it)
                while (lo < hi) { int m = (lo + hi + 1) / 2; if (heat[m].t <= upTo) lo = m; else hi = m - 1; }
                celsius = heat[lo].celsius; coolant = heat[lo].coolant;
                return coolant >= 0f;
            }
            if (temp == null) return false;
            bool runs = temp.enabled && !temp.Seized;
            celsius = temp.celsius; coolant = temp.coolantPct;
            if (!RaceReplay.Playing && Time.time >= nextHeat && heat.Count < 8000)
            {
                nextHeat = Time.time + 0.5f;
                heat.Add(new Warm { t = Time.time, celsius = celsius, coolant = runs ? coolant : -1f });
            }
            return runs;
        }

        void Steam(bool inReplay, float upTo)
        {
            float rate = 0f;
            if (Boils(inReplay, upTo, out float c, out float coolant))
            {
                bool holed = Now.radStage >= 2;
                float from = holed ? HoleSteamC : WeepSteamC;
                if (c >= from)
                {
                    float heat = Mathf.Clamp01((c - from) / 20f);
                    rate = holed ? Mathf.Lerp(14f, 30f, heat) : Mathf.Lerp(3f, 8f, heat);
                    if (coolant < 5f) rate *= 0.3f;   // little left to boil
                }
            }
            if (inReplay && Now.radStage == 0 && steam != null && steam.particleCount > 0) steam.Clear();      // (wound back to before the hit)
            if (rate <= 0f && steam == null) return;
            if (steam == null && !MakeSteam()) return;
            var em = steam.emission;
            em.rateOverTime = rate;
            var main = steam.main;
            bool hard = Now.radStage >= 2;
            main.startSize = new ParticleSystem.MinMaxCurve(hard ? 0.35f : 0.22f, hard ? 0.7f : 0.4f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(hard ? 1.2f : 0.5f, hard ? 2.6f : 1.0f);
            main.startColor = new Color(0.93f, 0.95f, 0.97f, hard ? 0.42f : 0.24f);
        }

        bool MakeSteam()
        {
            if (steamFailed) return false;
            var smoke = car.GetComponent<TireSmoke>();
            var mat = smoke != null ? smoke.material : null;
            if (mat == null) { steamFailed = true; return false; }
            var bx = body != null && body.box != null ? body.box : car.GetComponent<BoxCollider>();
            Vector3 c = bx != null ? bx.center : new Vector3(0f, 0.65f, 0f);
            Vector3 h = bx != null ? bx.size * 0.5f : new Vector3(0.9f, 0.65f, 2.2f);
            var go = new GameObject("RadiatorSteam") { layer = CarReflections.NoReflectLayer };
            go.transform.SetParent(bx != null ? bx.transform : car.transform, false);
            // the front of the bonnet, over the grille: where a core lets go
            go.transform.localPosition = c + new Vector3(0f, h.y * 0.35f, h.z * 0.78f);
            go.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);   // the box shape emits along +Z: up
            steam = go.AddComponent<ParticleSystem>();
            var main = steam.main;
            main.loop = true;
            main.playOnAwake = true;
            main.maxParticles = 96;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.7f);
            main.gravityModifier = -0.12f;
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            var em = steam.emission;
            em.rateOverTime = 0f;
            var sh = steam.shape;
            sh.shapeType = ParticleSystemShapeType.Box;
            sh.scale = new Vector3(h.x * 1.1f, 0.45f, 0.05f);
            sh.randomDirectionAmount = 0.25f;
            var col = steam.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var sz = steam.sizeOverLifetime;
            sz.enabled = true;
            sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 2.4f));
            var pr = go.GetComponent<ParticleSystemRenderer>();
            pr.sharedMaterial = mat;
            pr.renderMode = ParticleSystemRenderMode.Billboard;
            pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            pr.receiveShadows = false;
            pr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            pr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            steam.Play();
            return true;
        }

        // ================= the bags (cockpit) =================
        int bagsPlaced;
        float nextBagTry;
        static Mesh bagMesh;
        static Material bagMat;

        void PlaceBags()
        {
            if (TryClock < nextBagTry) return;
            nextBagTry = TryClock + TryAgain;
            var ci = car.GetComponentInChildren<CockpitInterior>(true);
            // not before the first look from the seat: the cabin is built early (chase view) but fitted only then, and a bag
            // placed before that stands from the car's zero point - the passenger's 26 cm before the driver's eyes (12-25)
            if (ci == null || ci.WheelTransform == null || !ci.Shown || ci.Current.scale <= 0f) return;
            var vinyl = CockpitModel.Mat("vinyl");
            if (vinyl == null) return;
            if (bagMat == null)
            {
                bagMat = new Material(vinyl) { name = "SRS_Bag", hideFlags = HideFlags.HideAndDontSave };
                bagMat.SetFloat("_Mode", 2f);    // SOLID: vertex rgb the colour, alpha the roughness
            }
            var ct = car.transform;
            var wheel = ci.WheelTransform;
            Quaternion facing = Quaternion.LookRotation(-ct.forward, ct.up);
            // the driver's: limp off the wheel's hub, turning with it
            Bag("SRS_Driver", wheel, wheel.position - ct.forward * 0.08f - ct.up * 0.03f, facing, 0.42f, ci.gameObject.layer);
            if (Now.bags >= 2)
            {
                // the passenger's: out of the top of the dash, draped over it
                Vector3 hub = ct.InverseTransformPoint(wheel.position);
                Vector3 at = ct.TransformPoint(new Vector3(-hub.x, hub.y + 0.10f, hub.z + 0.26f));
                Transform frame = ci.transform;   // (the cabin model is scaled per axis: a bag under it would skew)
                Bag("SRS_Passenger", frame, at, facing * Quaternion.Euler(18f, 0f, 0f), 0.58f, ci.gameObject.layer);
            }
            bagsPlaced = Now.bags;
            ci.CollectRenderers();
        }

        // ================= the cracked windscreen (cockpit) =================
        GameObject crack;
        float nextCrackTry;
        static Texture2D crackTex;

        /// <summary>A roof_glass row: a star of cracks on the windscreen, seen from
        /// the seat (a quad on the pane's own plane, PSX/Decal like the tyre smoke).</summary>
        void PlaceCrack()
        {
            if (TryClock < nextCrackTry) return;
            nextCrackTry = TryClock + TryAgain;
            if (!CrackPane(1, out var ci, out var smoke, out var vs, out var toWorld, out var n, out var centre)) return;
            var ct = car.transform;
            Vector3 up = Vector3.ProjectOnPlane(ct.up, n).normalized;
            Vector3 side = Vector3.Cross(up, n).normalized;
            float hub = ct.InverseTransformPoint(ci.WheelTransform != null ? ci.WheelTransform.position : centre).x;
            // the star on the passenger's half, low on the pane
            Vector3 at = centre + n * 0.012f - up * 0.06f + side * (Vector3.Dot(side, ct.right) * (hub > 0f ? -0.22f : 0.22f));
            crack = new GameObject("GlassCrack") { layer = ci.gameObject.layer };
            crack.transform.SetPositionAndRotation(at, Quaternion.LookRotation(-n, up));
            crack.transform.SetParent(ci.transform, true);
            var m = new Mesh { name = "GlassCrack" };
            const float H = 0.34f;
            m.vertices = new[] { new Vector3(-H, -H, 0f), new Vector3(-H, H, 0f), new Vector3(H, H, 0f), new Vector3(H, -H, 0f) };
            m.uv = new[] { new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0) };
            m.colors = new[] { Color.white, Color.white, Color.white, Color.white };
            m.triangles = new[] { 0, 1, 2, 0, 2, 3, 0, 2, 1, 0, 3, 2 };
            m.RecalculateBounds();
            crack.AddComponent<MeshFilter>().sharedMesh = m;
            var mr = crack.AddComponent<MeshRenderer>();
            mr.sharedMaterial = new Material(smoke.material) { name = "GlassCrack", mainTexture = CrackTex(), hideFlags = HideFlags.HideAndDontSave };
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            ci.CollectRenderers();
        }

        int crackLevel;
        Look crackFor;

        // crackglass143: the cockpit a crack waits for, the one it stands in (and how that was fitted), the one it cannot stand in
        bool crackWait;
        CockpitInterior crackNo;
        int crackNoLevel;
        Vector3 crackEye, crackScale;

        /// <summary>
        /// crackglass143: the windscreen a crack is laid on, in the world: its corners, its normal toward the cabin and
        /// its middle. From the arrays the model file gave (CockpitModel.Part.points, tris): the player keeps no readable
        /// copy of the mesh, which answered with nothing and two error lines, so no crack was ever seen from the seat.
        /// False: the cockpit is not here yet or not fitted to this car yet (its glass still stands about a metre off; the crack is
        /// laid as soon as it is), or it cannot take one - said once and never tried again in this cockpit at this level.
        /// </summary>
        bool CrackPane(int level, out CockpitInterior ci, out TireSmoke smoke, out Vector3[] vs, out Matrix4x4 toWorld, out Vector3 n, out Vector3 centre)
        {
            smoke = null; vs = null; toWorld = Matrix4x4.identity; n = centre = Vector3.zero;
            ci = Cockpit();
            crackWait = ci == null || ci.Current.scale <= 0f;
            if (crackWait || crackNo == ci && crackNoLevel == level) return false;
            smoke = car.GetComponent<TireSmoke>();
            var pane = ci.ScreenPart(out var at);
            if (smoke != null && smoke.material != null && pane != null && at != null)
            {
                vs = pane.points; toWorld = at.localToWorldMatrix;
                if (PanePlane(vs, pane.tris, toWorld, car.transform.forward, out n, out centre))
                {
                    crackEye = ci.Current.eye; crackScale = ci.Model.localScale;
                    return true;
                }
            }
            if (crackNo != ci) Debug.LogWarning("[Damage] no crack from the seat: " + (smoke == null || smoke.material == null ? "no material to draw it with" : "the cockpit's windscreen has no shape"));
            crackNo = ci; crackNoLevel = level;
            return false;
        }

        /// <summary>A pane's middle and its normal toward the cabin, by area over its triangles.</summary>
        public static bool PanePlane(Vector3[] vs, int[] ts, Matrix4x4 toWorld, Vector3 forward, out Vector3 n, out Vector3 centre)
        {
            Vector3 nSum = Vector3.zero, cSum = Vector3.zero;
            float aSum = 0f;
            for (int i = 0; vs != null && ts != null && i + 2 < ts.Length; i += 3)
            {
                Vector3 a = toWorld.MultiplyPoint3x4(vs[ts[i]]), b = toWorld.MultiplyPoint3x4(vs[ts[i + 1]]), c = toWorld.MultiplyPoint3x4(vs[ts[i + 2]]);
                Vector3 x = Vector3.Cross(b - a, c - a);
                if (Vector3.Dot(x, forward) > 0f) x = -x;           // every face toward the cabin
                float area = x.magnitude * 0.5f;
                nSum += x;
                cSum += (a + b + c) / 3f * area;
                aSum += area;
            }
            n = nSum.normalized; centre = aSum >= 1e-4f ? cSum / aSum : Vector3.zero;
            return aSum >= 1e-4f;
        }

        /// <summary>The break went with a cockpit built anew, or its cockpit was fitted to another body since.</summary>
        bool CrackLost => crack == null || paneCi != null && paneCi.Model != null && (paneCi.Current.eye != crackEye || paneCi.Model.localScale != crackScale);

        /// <summary>
        /// Damage round 2: the windscreen's break from the seat - a chip, a
        /// crack or a web (DamageGlass.CockpitTexture), on the pane's own plane
        /// where the incident struck it (the struck side, low for a front hit).
        /// Thin pale lines: the road stays plain between them.
        /// </summary>
        void PlaceBreak(int level)
        {
            if (TryClock < nextCrackTry) return;
            nextCrackTry = TryClock + TryAgain;
            DropCrack();
            if (level <= 0) { crackLevel = 0; return; }
            if (!CrackPane(level, out var ci, out var smoke, out var vs, out var toWorld, out var n, out var centre)) return;
            var ct = car.transform;
            Vector3 up = Vector3.ProjectOnPlane(ct.up, n).normalized;
            Vector3 right = Vector3.ProjectOnPlane(ct.right, n).normalized;
            float minU = float.PositiveInfinity, maxU = float.NegativeInfinity, maxR = 0f;
            foreach (var v in vs)
            {
                Vector3 w = toWorld.MultiplyPoint3x4(v) - centre;
                float u = Vector3.Dot(w, up);
                minU = Mathf.Min(minU, u); maxU = Mathf.Max(maxU, u);
                maxR = Mathf.Max(maxR, Mathf.Abs(Vector3.Dot(w, right)));
            }
            crack = Quad(level, Now.hitW);
            // DAMAGE-1224: what earlier hits left stays beside it (each on its own square, a hair nearer the glass)
            if (DamageGlass.ByTouch)
                for (int o = 0; o < DamageGlass.OldMarks; o++)
                {
                    var was = DamageGlass.Old(Now, o);
                    if (was.w != 0f) Quad(DamageGlass.OldLevel(was), was, 0.0008f * (o + 1)).transform.SetParent(crack.transform, true);
                }
            crackLevel = level; crackFor = Now;
            ci.CollectRenderers();

            GameObject Quad(int level, Vector4 hit, float back = 0f)
            {
                float fy = Mathf.Clamp(hit.y, 0.12f, 0.88f);
                float off = 0.012f - back;
                Vector3 at = centre + n * off + right * (Mathf.Clamp(hit.x, -1f, 1f) * 0.75f * maxR) + up * Mathf.Lerp(minU, maxU, fy);
                float H = DamageGlass.QuadMetres(level) * 0.5f;
                // DAMAGE-1224: a crack from an edge, or a roof's web - the square stands with one corner in the pane's own, turned to it below
                bool edge = level == 4 || level == 3 && DamageGlass.ByTouch, over = edge && hit.y > 0.5f;
                float to = hit.x > 0f ? -1f : 1f;
                if (edge) at = centre + n * off - right * (to * maxR * (over ? 0.80f : 0.97f)) + up * (over ? maxU - 0.01f : minU + 0.01f) + right * (to * H) + up * (over ? -H : H);
                var crack = new GameObject("GlassCrack") { layer = ci.gameObject.layer };
                crack.transform.SetPositionAndRotation(at, Quaternion.LookRotation(-n, up));
                crack.transform.SetParent(ci.transform, true);
                var m = new Mesh { name = "GlassCrack" };
                m.vertices = new[] { new Vector3(-H, -H, 0f), new Vector3(-H, H, 0f), new Vector3(H, H, 0f), new Vector3(H, -H, 0f) };
                m.uv = new[] { new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0) };
                if (edge)
                {
                    bool turn = Vector3.Dot(crack.transform.right, right) * to < 0f;
                    var uv = m.uv;
                    for (int i = 0; i < 4; i++) { if (turn) uv[i].x = 1f - uv[i].x; if (over) uv[i].y = 1f - uv[i].y; }
                    m.uv = uv;
                }
                m.colors = new[] { Color.white, Color.white, Color.white, Color.white };
                m.triangles = new[] { 0, 1, 2, 0, 2, 3, 0, 2, 1, 0, 3, 2 };
                m.RecalculateBounds();
                crack.AddComponent<MeshFilter>().sharedMesh = m;
                var mr = crack.AddComponent<MeshRenderer>();
                mr.sharedMaterial = new Material(smoke.material)
                {
                    name = "GlassCrack", mainTexture = DamageGlass.CockpitTexture(level, hit.z, hit.w), hideFlags = HideFlags.HideAndDontSave,
                };
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                return crack;
            }
        }

        /// <summary>The break off the glass, with what was made for it (its pictures are a megabyte each).</summary>
        void DropCrack()
        {
            if (crack == null) return;
            foreach (var r in crack.GetComponentsInChildren<MeshRenderer>(true))
            {
                var m = r.sharedMaterial; var f = r.GetComponent<MeshFilter>();
                if (f != null) DestroyNow(f.sharedMesh);
                if (m == null) continue;
                if (m.mainTexture != crackTex) DestroyNow(m.mainTexture);
                DestroyNow(m);
            }
            DestroyNow(crack); crack = null;
        }

        CockpitInterior paneCi;
        Vector4 panePushed = new Vector4(-1f, 0f, 0f, 0f);

        /// <summary>
        /// Damage round 3 (round 2 left it: "from the cockpit only the
        /// windscreen shows breaks"): the cockpit's own side and rear panes
        /// crazed or shattered as the shell's are (PSX/CabinGlass _PSXBreak,
        /// DamageGlass.CockpitPane), each on the car's side it stands on. Pushed
        /// when the panes change or the cockpit is built anew; nothing else.
        /// </summary>
        void CockpitPanes()
        {
            if (Cockpit() == null) return;
            if (panePushed == Now.panes) return;
            panePushed = Now.panes;
            paneCi.SetPaneBreaks(DamageGlass.CockpitPane(Now.panes.z, Now.hitL, false),
                                 DamageGlass.CockpitPane(Now.panes.w, Now.hitT, false),
                                 DamageGlass.CockpitPane(Now.panes.y, Now.hitX, true));
        }

        /// <summary>This car's cockpit, looked for only while there is none.</summary>
        CockpitInterior Cockpit()
        {
            if (paneCi == null || paneCi.transform.parent == null || !paneCi.transform.IsChildOf(car.transform))
            {
                paneCi = car.GetComponentInChildren<CockpitInterior>(true);
                panePushed.x = -1f;
            }
            return paneCi;
        }

        /// <summary>The cockpit's windscreen break, as placed (tests and the picture tools).</summary>
        public int CrackLevel => crackLevel;
        public GameObject CrackObject => crack;

        /// <summary>A star of cracks: jagged rays from a strike and broken rings round it.</summary>
        static Texture2D CrackTex()
        {
            if (crackTex != null) return crackTex;
            const int S = 256;
            var px = new Color32[S * S];
            var rng = new System.Random(1999);
            Vector2 c0 = new Vector2(S * 0.5f, S * 0.5f);
            void Dot(Vector2 p, byte a)
            {
                int x = Mathf.RoundToInt(p.x), y = Mathf.RoundToInt(p.y);
                for (int dy = 0; dy <= 1; dy++)
                    for (int dx = 0; dx <= 1; dx++)
                    {
                        int xx = x + dx, yy = y + dy;
                        if (xx < 0 || yy < 0 || xx >= S || yy >= S) continue;
                        int k = yy * S + xx;
                        if (px[k].a < a) px[k] = new Color32(235, 238, 240, a);
                    }
            }
            void Line(Vector2 a, Vector2 b, byte alpha)
            {
                int n = Mathf.CeilToInt((b - a).magnitude * 1.5f);
                for (int i = 0; i <= n; i++) Dot(Vector2.Lerp(a, b, i / (float)Mathf.Max(1, n)), alpha);
            }
            int rays = 11;
            for (int r = 0; r < rays; r++)
            {
                float ang = (r + (float)rng.NextDouble() * 0.6f) / rays * Mathf.PI * 2f;
                Vector2 p = c0;
                float len = S * (0.30f + 0.18f * (float)rng.NextDouble());
                for (float d = 0f; d < len; d += 9f)
                {
                    ang += ((float)rng.NextDouble() - 0.5f) * 0.35f;
                    Vector2 q = p + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * 9f;
                    Line(p, q, (byte)Mathf.Lerp(220f, 90f, d / len));
                    p = q;
                }
            }
            foreach (float rad in new[] { 10f, 24f, 44f })
                for (float a = 0f; a < Mathf.PI * 2f; a += 0.22f)
                    if (rng.NextDouble() < 0.7)
                    {
                        float r1 = rad * (0.9f + 0.2f * (float)rng.NextDouble());
                        Line(c0 + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r1,
                             c0 + new Vector2(Mathf.Cos(a + 0.22f), Mathf.Sin(a + 0.22f)) * r1 * (0.9f + 0.2f * (float)rng.NextDouble()), 170);
                    }
            crackTex = new Texture2D(S, S, TextureFormat.RGBA32, true) { name = "GlassCrack", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            crackTex.SetPixels32(px);
            crackTex.Apply(true);
            return crackTex;
        }

        static void Bag(string name, Transform parent, Vector3 at, Quaternion rot, float width, int layer)
        {
            var go = new GameObject(name) { layer = layer };
            go.transform.SetPositionAndRotation(at, rot);
            go.transform.SetParent(parent, true);
            float s = parent.lossyScale.x;
            go.transform.localScale = Vector3.one * (width / Mathf.Max(1e-3f, Mathf.Abs(s)));
            go.AddComponent<MeshFilter>().sharedMesh = BagMesh();
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = bagMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }

        /// <summary>A spent bag, one unit across: a flattened sphere with limp
        /// folds, its lower half sagging toward the lap (+Z faces the occupant).</summary>
        static Mesh BagMesh()
        {
            if (bagMesh != null) return bagMesh;
            const int nu = 18, nv = 10;
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var col = new List<Color>();
            var tri = new List<int>();
            for (int j = 0; j <= nv; j++)
            {
                float th = Mathf.PI * j / nv;
                for (int i = 0; i <= nu; i++)
                {
                    float ph = 2f * Mathf.PI * i / nu;
                    var s = new Vector3(Mathf.Sin(th) * Mathf.Cos(ph), Mathf.Cos(th), Mathf.Sin(th) * Mathf.Sin(ph));
                    float fold = 1f + 0.10f * Mathf.Sin(ph * 5f + th * 3f) * Mathf.Sin(th * 2f);
                    var p = new Vector3(s.x * 0.5f, s.y * 0.44f, s.z * 0.15f) * fold;
                    float sag = (1f - s.y) * 0.5f;
                    p.y -= 0.10f * sag;
                    p.z += 0.06f * sag;
                    v.Add(p);
                    n.Add(new Vector3(s.x / 0.5f, s.y / 0.44f, s.z / 0.15f).normalized);
                    float shade = 0.80f + 0.06f * Mathf.Sin(ph * 7f + th * 5f);
                    col.Add(new Color(shade + 0.04f, shade + 0.03f, shade - 0.02f, 0.85f));
                }
            }
            for (int j = 0; j < nv; j++)
                for (int i = 0; i < nu; i++)
                {
                    int a = j * (nu + 1) + i, b = a + nu + 1;
                    // both windings: a limp bag is seen from any side
                    tri.Add(a); tri.Add(b); tri.Add(a + 1);
                    tri.Add(a + 1); tri.Add(b); tri.Add(b + 1);
                    tri.Add(a); tri.Add(a + 1); tri.Add(b);
                    tri.Add(a + 1); tri.Add(b + 1); tri.Add(b);
                }
            bagMesh = new Mesh { name = "SRS_Bag" };
            bagMesh.SetVertices(v);
            bagMesh.SetNormals(n);
            bagMesh.SetColors(col);
            bagMesh.SetTriangles(tri, 0);
            bagMesh.RecalculateBounds();
            bagMesh.RecalculateTangents();
            return bagMesh;
        }
    }

    /// <summary>
    /// SRS (design §3.1): on a car fitted with bags (car_facts.json airbags), a
    /// FRONTAL hit - the push on the car within 30 degrees of straight back, the
    /// nose or a front corner - fires them with a chance that ramps from 0 at a
    /// 3.5 m/s delta-V (along the car) to 1 at 6 m/s. The row srs_deployed
    /// (hidden, R0b's cause stamped by DamageBank like every hit row; mag = the
    /// bags that fired) costs the bag set (FaultCatalog). Read against the
    /// incident's own dice, so as the pulse grows it only ever fires, once.
    /// PSX_FAULT_SRS=0 = no bag fires. The SRS lamp is R2a's.
    /// </summary>
    public static class SrsBag
    {
        /// <summary>
        /// One call after every DamageModel.Resolve in a ledger: the crush order
        /// (every ledger) and the bags (the career car's). Rows are only added.
        /// </summary>
        public static void AfterResolve(Incident inc, bool banks)
        {
            CrushOrder(inc);
            Roll(inc, banks);
        }

        /// <summary>PSX_FAULT_CRUSH=0 = the zone table's dice alone at the top bands.</summary>
        public static bool CrushOn = System.Environment.GetEnvironmentVariable("PSX_FAULT_CRUSH") != "0";

        /// <summary>
        /// THE CRUSH ORDER at the top bands (design §3.1: cover, bar, lamps, hood,
        /// condenser, radiator, core support, rails): a FRONT or REAR hit that
        /// crushes past a part takes it whatever its die said. Band 4 (8-10 m/s):
        /// the cover crushed (panel stage 3) and the struck side's lamp (both on a
        /// square hit); band 5 (10+, the core support ~100%): both lamps and, in
        /// front, the radiator crushed (stage 3, its leak live at once). An 80 mph
        /// tree reads as a wreck, not as one cracked lamp.
        /// </summary>
        public static void CrushOrder(Incident inc)
        {
            if (!CrushOn || inc == null || inc.kind != DamageModel.KHit || inc.band < 4) return;
            int z = inc.zone;
            if (z != DamageModel.ZFront && z != DamageModel.ZRear) return;
            var o = inc.outcome;
            Add(o, DamageModel.PanelId, 3, 8f, z, inc.side);
            // (DAMAGE-1224, LAB "crashbody": struck on one side the far lamp stands there whole, so it stays lit as well)
            if (inc.side == 0 || inc.band >= 5 && !CrashShape.On) { Add(o, DamageModel.LampId, 1, 0f, z, -1); Add(o, DamageModel.LampId, 1, 0f, z, 1); }
            else Add(o, DamageModel.LampId, 1, 0f, z, inc.side);
            if (z == DamageModel.ZFront && inc.band >= 5)
            {
                Add(o, DamageModel.RadiatorId, 3, DamageModel.LeakPctMin[3], z, 0);
                o.leakPctMin = Mathf.Max(o.leakPctMin, DamageModel.LeakPctMin[3]);
                o.radiatorLoss = Mathf.Max(o.radiatorLoss, 52f);
            }
        }

        /// <summary>As DamageModel's AddRow: one row per id, zone and side
        /// (the radiator one per car), raised, never doubled.</summary>
        static void Add(Outcome o, string id, int stage, float mag, int zone, int side)
        {
            bool one = id == DamageModel.RadiatorId;
            for (int i = 0; i < o.rows.Count; i++)
            {
                var r = o.rows[i];
                if (r.id != id || (!one && (r.zone != zone || r.side != side))) continue;
                if (stage > r.stage) o.rows[i] = new Row { id = id, stage = stage, mag = Mathf.Max(mag, r.mag), zone = r.zone, side = r.side, corner = -1 };
                return;
            }
            o.rows.Add(new Row { id = id, stage = stage, mag = mag, zone = zone, side = side, corner = -1 });
        }

        public const string Id = "srs_deployed";
        public const float FromMps = 3.5f, SureMps = 6f;
        public static readonly float FrontCosMin = Mathf.Cos(30f * Mathf.Deg2Rad);
        /// <summary>DamageModel's water die: a hit never reads it.</summary>
        const int Die = 11;

        /// <summary>How square on from the front a push on the car is (1 dead
        /// ahead, below 0.87 outside the 30-degree cone), in the box frame.</summary>
        public static float FrontCos(Vector3 pushLocal)
        {
            float h = Mathf.Sqrt(pushLocal.x * pushLocal.x + pushLocal.z * pushLocal.z);
            return h < 1e-4f ? 0f : -pushLocal.z / h;
        }

        /// <summary>The bags this drive's car has: 0 none, 1 driver, 2 dual.</summary>
        public static int Fitted()
        {
            var f = CarFacts.Get(RaceHandoff.CarSpecId);
            return f == null || !f.HasAirbag ? 0 : f.HasPassengerAirbag ? 2 : 1;
        }

        /// <summary>After DamageModel.Resolve (the career car's ledger only).</summary>
        public static void Roll(Incident inc, bool banks)
        {
            if (!DamageLook.SrsOn || !banks || inc == null || inc.kind != DamageModel.KHit) return;
            bool frontal = inc.zone == DamageModel.ZFront || (inc.zone == DamageModel.ZCorner && inc.corner >= 0 && inc.corner < 2);
            if (!frontal || inc.frontCos < FrontCosMin) return;
            float p = Mathf.InverseLerp(FromMps, SureMps, inc.dv * inc.frontCos);
            float die = inc.draws != null && inc.draws.Length > Die ? inc.draws[Die] : 0.5f;
            if (p <= 0f || die >= p) return;
            int bags = Fitted();
            if (bags == 0) return;
            inc.outcome.rows.Add(new Row { id = Id, stage = 1, mag = bags, zone = DamageModel.ZFront, side = inc.side, corner = -1 });
        }
    }
}
