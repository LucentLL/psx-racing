using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// Going to look at a car somebody is selling: the walk-round, the test
    /// drive, the haggle, and the price that moves as you find things.
    ///
    /// Ported from the monolith's private-seller overlay
    /// (driver_city_charlotte_v8_99_126_89.html, drawSellerOverlay at :49478
    /// and its five actions) rather than from the TS rewrite, which never grew
    /// one. Its five buttons are this file's five verbs: PURCHASE, HAGGLE,
    /// INSPECT, TEST DRIVE, WALK AWAY.
    ///
    /// THE ONE IDEA THAT MAKES IT WORK is that the faults are rolled when you
    /// arrive, not when you buy — so the car has real problems while you are
    /// standing in front of it, and everything you fail to find comes home in
    /// the boot. <see cref="Adopt"/> is therefore not "create a car"; it is
    /// "keep the one you have been looking at".
    ///
    /// Three deliberate departures from the source, all of them bugs there:
    ///   * the monolith throws the advertised condition away at purchase and
    ///     rerolls 80-95 for everybody, so a 40% beater and a 95% cream puff
    ///     arrived identical. Here the advert is honest about condition and
    ///     lies only by omission, which is the whole point of an inspection.
    ///   * it mutates listing.price on the dealer path, baking a fault discount
    ///     into the sticker for ever. The offer lives on the VISIT here.
    ///   * its mid-drive symptom stream is dead code (updateTestDrive is never
    ///     called). <see cref="AfterDrive"/> is the end-of-drive roll, and it
    ///     runs.
    /// </summary>
    [System.Serializable]
    public class Viewing
    {
        /// <summary>Which advert this visit is about. See
        /// <see cref="Viewings.KeyOf"/> — a listing has no id of its own, so
        /// the key is built from what makes it unique in the paper.</summary>
        public string key = "";
        /// <summary>"paper" for the classifieds, "lot" for the dealership.
        /// Kept because the two differ in what they will let you do, not just
        /// in where they are.</summary>
        public string source = "paper";
        /// <summary>life152: a car that does not run (Shells): sold as it lies, all that is wrong with it already in the price.</summary>
        public bool shell;
        /// <summary>The advert's number. NEVER written to — the sticker is the
        /// sticker, and a discount you talked them into is not a price cut for
        /// the next person to read the paper.</summary>
        public int askPrice;
        /// <summary>What the seller will take today, given what you have both
        /// found and said.</summary>
        public int offerPrice;
        public bool haggled;
        public bool lookedOver;
        /// <summary>Day of the last walk-round (HIDDEN-1222; 0 = never, or an old save):
        /// one a day, and a new day may look again - nothing it says tells whether the
        /// last one missed something.</summary>
        public int lookDay;
        public bool testDrove;
        /// <summary>The seller has been ASKED for stands / for the keys, and
        /// what they said. Asked once per visit: a seller who said no does not
        /// say yes because you asked again, and one who said yes stays asked.
        /// </summary>
        public bool standsAsked;
        public bool standsRefused;
        public bool driveAsked;
        public bool driveRefused;
        /// <summary>
        /// What the seller's own behaviour has handed you to bargain with.
        ///
        /// A refusal is INFORMATION: a seller who will not put the car on
        /// stands or hand over the keys is a seller whose car you cannot
        /// check, and "then I'm not paying sight-unseen money" is the natural
        /// reply. Each refusal banked here makes the next haggle harder to
        /// rebuff and worth more — which turns a locked door into a tool
        /// instead of a dead end.
        /// </summary>
        public int leverage;
        /// <summary>Day the visit's activity slot was paid for. -1 until you
        /// actually turn up. Re-entering the same day is free, exactly like
        /// <see cref="Inspection"/>'s own day latch.</summary>
        public int visitDay = -1;
        /// <summary>He went to see it in Charlotte (Town.CityVisit): what is said, is said there. A game left at the seller's and loaded
        /// again starts at home, and the seller is not.</summary>
        public bool inCity;
        /// <summary>
        /// The car itself, carrying its faults — NOT in <c>LifeState.cars</c>.
        ///
        /// A phantom OwnedCar rather than fields bolted onto CarListing,
        /// because every tool that could tell the player something about it —
        /// the inspection map, the X-ray, the fault list, the effect
        /// aggregator — is OwnedCar-typed end to end. Giving the visit a real
        /// car means all of it works on a stranger's car with no second
        /// implementation, and buying is then a move rather than a copy.
        /// </summary>
        public OwnedCar car;

        // ---- NAME WHAT YOU FELT (v25, R0b). A test drive reveals nothing by
        // dice; the player says what they felt, and the seller either has to
        // agree (a true claim reprices by that fault's tier, the part never
        // named) or calls the bluff (a false one ends the haggle for the day).
        /// <summary>Day of the last test drive (0 = never): one per visit-day.</summary>
        public int driveDay;
        /// <summary>What that drive did (FaultSymptoms.Cond* bits), measured.</summary>
        public int driveConds;
        /// <summary>Chips already said after that drive (bits by chip index).</summary>
        public int saidChips;
        /// <summary>Day a false claim shut the conversation (0 = never).</summary>
        public int shutDay;
        /// <summary>Ids of the faults a true claim made the seller own up to.
        /// They price like a find; they are NOT found (still hidden, unnamed).</summary>
        public List<string> felt = new List<string>();
    }

    public static class Viewings
    {
        /// <summary>Cost of turning up: one activity slot, once per day, the
        /// same shape and the same reason as opening an inspection.</summary>
        public const int VisitSlots = 1;

        /// <summary>
        /// A listing's identity.
        ///
        /// CarListing has no id — it is generated, held in a list and matched
        /// by reference everywhere else. specId alone is not enough (the same
        /// model can be relisted next week at a different price and it is a
        /// different car), so the expiry day goes in: two listings alive at
        /// once cannot share both.
        /// </summary>
        public static string KeyOf(CarListing l) =>
            l == null ? "" : l.specId + "@" + l.expiresDay + "@" + l.price;

        public static Viewing Find(LifeState s, CarListing l)
        {
            if (s == null || l == null) return null;
            string k = KeyOf(l);
            foreach (var v in s.viewings) if (v.key == k) return v;
            return null;
        }

        public static Viewing ByKey(LifeState s, string key)
        {
            if (s == null || string.IsNullOrEmpty(key)) return null;
            foreach (var v in s.viewings) if (v.key == key) return v;
            return null;
        }

        /// <summary>The advert a visit belongs to, or null when it has expired
        /// out of the paper while the player was looking elsewhere.</summary>
        public static CarListing ListingFor(LifeState s, Viewing v)
        {
            if (s == null || v == null) return null;
            foreach (var l in s.newspaper) if (KeyOf(l) == v.key) return l;
            foreach (var l in s.dealerLot) if (KeyOf(l) == v.key) return l;
            if (s.yardShells != null) foreach (var l in s.yardShells) if (l != null && KeyOf(l) == v.key) return l;
            return null;
        }

        /// <summary>
        /// Start (or resume) a visit. The faults are rolled ONCE, here, and
        /// live on the visit from then on — going back tomorrow does not give
        /// the car a different set of problems.
        /// </summary>
        public static Viewing Open(LifeState s, CarListing l, string source)
        {
            var v = Find(s, l);
            if (v != null) return v;

            if (l.shell)
            {
                v = new Viewing { key = KeyOf(l), source = source, askPrice = l.price, shell = true, car = Shells.Car(s, l, "view#" + KeyOf(l)) };
                v.offerPrice = Reprice(v);
                s.viewings.Add(v);
                return v;
            }
            var spec = CarCatalog.Get(l.specId);
            var car = new OwnedCar
            {
                // Prefixed so nothing can mistake it for something the player
                // owns — the id ends up on PendingPart, on loans and on the
                // inspection latches, and a phantom leaking into any of those
                // would be a car in the garage that is not in the garage.
                id = "view#" + KeyOf(l),
                displayName = l.displayName,
                specId = l.specId,
                catalogPrice = spec != null ? spec.price : l.price,
                paidPrice = l.price,
                odoMiles = l.odoMiles,
                fuel = Random.Range(25f, 60f),
                engine = l.cond, tires = l.cond, carHP = l.cond, paint = l.cond,
            };

            string origin = spec != null && !string.IsNullOrEmpty(spec.origin) ? spec.origin : "jpn";
            int today = s != null ? s.day : 0;
            if (!l.isNew)
            {
                var used = FaultCatalog.RollUsedFaults(l.cond, l.odoMiles, origin);
                FaultCause.StampAll(used, FaultCause.PreviousOwner, today, l.odoMiles);
                car.faults.AddRange(used);
            }

            // R0b: the advertised problem is the row its words mean (FaultIds.
            // ForProblem), disclosed by the seller - and BEFORE the cooling
            // seed, so a "Leaky radiator" car gets the core that phrase says.
            // PSX_FAULT_USEDIDS=0: a random row of a lane, after the seed.
            bool mapped = FaultLeaks.UsedIdsOn && !string.IsNullOrEmpty(l.problem);
            if (mapped) FaultIds.Disclose(car, l.problem, origin, today);

            KeepsToTheAdvert(s, l, car, origin, today);

            // The cooling system, AFTER the faults — the seed reads them, so a
            // car whose used-fault roll turned up "Radiator & Hoses" gets the
            // core and the rubber that fault describes rather than a fresh set
            // with a note attached.
            CoolingModel.Seed(car, l.cond);

            // The advertised problem is the one thing the seller told you, so
            // it arrives already diagnosed and already in the asking price —
            // the listing was 45% off for it. Same rule CarMarket.Buy had.
            if (!mapped && !string.IsNullOrEmpty(l.problem))
            {
                var f = FaultCatalog.RollWearFault(car, ProblemStat(l.problem), false, "wear", origin);
                if (f != null)
                {
                    f.hidden = false; f.diagnosed = true;
                    FaultCause.Stamp(f, FaultCause.Seller, today, l.odoMiles, l.problem);
                    car.faults.Add(f);
                }
            }

            v = new Viewing
            {
                key = KeyOf(l),
                source = source,
                askPrice = l.price,
                car = car,
            };
            v.offerPrice = Reprice(v);
            s.viewings.Add(v);
            return v;
        }

        /// <summary>Turning up costs a slot, once a day. Returns the reason it
        /// could not happen, or null.</summary>
        public static string Arrive(LifeState s, Viewing v)
        {
            if (s == null || v == null) return "no car to see";
            v.inCity = false;
            if (v.visitDay == s.day) return null;          // already here today
            // Spend BEFORE stamping the day, for the reason Inspection.Enter
            // spells out: spending the last slot rolls the calendar, and a
            // pre-stamp then writes yesterday onto the visit and charges twice.
            LifeRules.SpendActivitySlot(s, LifeRules.ActViewing);
            v.visitDay = s.day;
            // A new day is a new conversation. The seller has stopped feeling
            // generous and the walk-round is worth doing again on a car you
            // have since learnt something about.
            v.haggled = false;
            return null;
        }

        /// <summary>He stands at the car in Charlotte (Town.CityVisit): the visit is today's. The block of the day is not spent
        /// here: the drive home is the end of that afternoon and pays for it (LifeRules.ApplyRaceResult).</summary>
        public static void ArriveInPerson(LifeState s, Viewing v)
        {
            if (s == null || v == null) return;
            v.inCity = true;
            if (v.visitDay == s.day) return;
            v.visitDay = s.day;
            v.haggled = false;
        }

        /// <summary>
        /// The walk-round: kick the tyres, look under the bonnet, run the
        /// engine on the drive.
        ///
        /// Rolls every hidden fault that is NOT test-drive-only. Skill helps a
        /// little, the same 0.003 per point the garage inspection uses, so the
        /// two ways of looking at a car agree about what being good at this is
        /// worth. Once a day — a second look is a second day.
        /// </summary>
        public static int LookOver(LifeState s, Viewing v)
        {
            if (v == null || v.car == null || LookedOverToday(s, v)) return 0;
            bool why = v.shell && !Shells.EngineSeen(v);   // life152: the hood is up, and that is why it does not run
            v.lookedOver = true;
            v.lookDay = s != null ? s.day : 0;
            int found = why ? 1 : 0, was = Reprice(v);
            foreach (var f in v.car.faults)
            {
                if (!f.hidden) continue;
                if (FaultCatalog.IsTestDriveOnly(f.id)) continue;
                float p = FaultCatalog.TierDetect(FaultCatalog.TierOf(f.id)) +
                          (s != null ? s.mechSkill : 0f) * 0.003f;
                if (Random.value > Mathf.Clamp(p, 0.05f, 0.95f)) continue;
                f.hidden = false; f.diagnosed = true;
                found++;
            }
            if (found > 0) ComeDown(v, was);
            return found;
        }

        /// <summary>The visit this car belongs to (a car for sale, being looked at), or null.</summary>
        public static Viewing VisitOf(LifeState s, OwnedCar car)
        {
            if (s == null || car == null || s.viewings == null) return null;
            foreach (var v in s.viewings) if (v != null && v.car != null && v.car.id == car.id) return v;
            return null;
        }

        /// <summary>
        /// Something new is out in the open: the seller comes down for it, from where the
        /// conversation stands (a haggle already won is not given back). One rule for the
        /// walk-round, for what turns up under the car (GET UNDER IT) and for NAME WHAT YOU FELT.
        /// <paramref name="was"/> is
        /// Reprice before the look. Returns how much came off.
        /// </summary>
        public static int ComeDown(Viewing v, int was)
        {
            if (v == null || was <= 0) return 0;
            int now = Reprice(v), offer = v.offerPrice;
            if (now >= was) return 0;
            v.offerPrice = Mathf.Max(200, Mathf.Min(now, Mathf.RoundToInt(offer * (now / (float)was))));
            if (v.shell) v.offerPrice = Mathf.Clamp(v.offerPrice, Mathf.Min(offer, Shells.Floor(v.car)), offer);
            return Mathf.Max(0, offer - v.offerPrice);
        }

        /// <summary>Has the walk-round been done today?</summary>
        public static bool LookedOverToday(LifeState s, Viewing v) =>
            v != null && v.lookedOver && (s == null || v.lookDay == s.day);

        /// <summary>
        /// What the drive told you. Every hidden TEST-DRIVE-ONLY fault gets its
        /// one roll, and a find reopens the haggle — which is the whole
        /// economy of asking for the keys: you are buying information you can
        /// then spend.
        /// </summary>
        public static int AfterDrive(LifeState s, Viewing v)
        {
            if (v == null || v.car == null) return 0;
            v.testDrove = true;
            if (FaultLeaks.FeltOn)
            {
                // R0b: THE DRIVE REVEALS NOTHING BY DICE. The seller's faults
                // acted on the car out there (that is what the drive is for);
                // what the drive did is kept for NAME WHAT YOU FELT, and the
                // player says what they felt - or says nothing.
                v.driveDay = s != null ? s.day : v.driveDay;
                v.driveConds = TestDriveFeel.Take(v.key);
                v.saidChips = 0;
                return 0;
            }
            int found = 0;
            foreach (var f in v.car.faults)
            {
                if (!f.hidden) continue;
                if (!FaultCatalog.IsTestDriveOnly(f.id)) continue;
                float p = FaultCatalog.TierDetect(FaultCatalog.TierOf(f.id)) +
                          (s != null ? s.mechSkill : 0f) * 0.002f;
                if (Random.value > Mathf.Clamp(p, 0.05f, 0.95f)) continue;
                f.hidden = false; f.diagnosed = true;
                found++;
            }
            if (found > 0)
            {
                v.offerPrice = Reprice(v);
                v.haggled = false;   // new information, new conversation
            }
            return found;
        }

        // ---- R0b: one drive a visit-day, and NAME WHAT YOU FELT ----

        /// <summary>Less of its engine's push than this left by its faults, and a car does not pull away from a kerb.</summary>
        public const float PullsAwayFrom = 0.35f;

        /// <summary>
        /// A car for sale that cannot be driven off the spot, in its seller's words (null: it can). The two worst rows
        /// together, a slipping gearbox and a worn-out engine, or one of them on a car that has more besides; one to four
        /// tired cars in a hundred. It is not offered for a drive: he says so, and the tow home is in the price.
        /// </summary>
        public static string TowOnly(Viewing v) =>
            v != null && v.shell ? "IT GOES HOME ON A TRUCK" : v == null || !Town.CityVisit.On || v.source == "lot" || !WontPullAway(v.car) ? null :
            (HasClutchRow(v.car) ? "CLUTCH" : "ENGINE") + " IS GONE: IT LEAVES ON A TOW TRUCK";

        public static bool WontPullAway(OwnedCar car) =>
            car != null && (car.engineBlown || CrashFates.Undrivable(car) || FaultCatalog.Aggregate_(car).accelMult < PullsAwayFrom);

        static bool HasClutchRow(OwnedCar car) => car.faults.Exists(f => f != null && f.id == "trans_slip");

        /// <summary>What the advert says is wrong. Two in five of the bad gearboxes do not move at all, and the advert says so.</summary>
        public static string AdSays(CarListing l) => l != null && l.shell ? Shells.Problem + ", tow it home" : NeedsTow(l) ? "Needs clutch, tow it home" : l.problem;

        /// <summary>An advert for a car that does not move under its own power (it stands at a house, never on a lot: CitySpots.Of).</summary>
        public static bool NeedsTow(CarListing l) =>
            l != null && l.shell || Town.CityVisit.On && l != null && !l.isNew && l.problem == "Bad transmission" && Town.CitySpots.Hash(KeyOf(l)) % 5 < 2;

        /// <summary>The car keeps to what the advert and the place say: one that needs a tow does not pull away, one that its seller drove
        /// to a car park does (its worst row that he has not told goes).</summary>
        static void KeepsToTheAdvert(LifeState s, CarListing l, OwnedCar car, string origin, int today)
        {
            if (!Town.CityVisit.On || l == null) return;
            if (NeedsTow(l))
            {
                for (int i = 0; i < 200 && !WontPullAway(car); i++)
                    foreach (var f in FaultCatalog.RollUsedFaults(20, 200000f, origin))
                    {
                        if (f.id != FaultIds.UsedEngineWorn || car.faults.Exists(o => o.id == f.id)) continue;
                        FaultCause.Stamp(f, FaultCause.PreviousOwner, today, l.odoMiles);
                        car.faults.Add(f);
                    }
                return;
            }
            var at = Town.CitySpots.Of(s, l);
            if (at == null || !at.IsLot) return;
            while (WontPullAway(car))
            {
                CarFault worst = null;
                foreach (var f in car.faults)
                    if (f != null && f.cause != FaultCause.Seller && (worst == null || FaultCatalog.Effect(f.id).accelMult < FaultCatalog.Effect(worst.id).accelMult)) worst = f;
                if (worst == null) return;
                car.faults.Remove(worst);
            }
        }

        /// <summary>Why the keys cannot go out again today, or null. One test
        /// drive per visit-day (PSX_FAULT_FELT=0: as many as you like).</summary>
        public static string DriveRefusedToday(LifeState s, Viewing v)
        {
            if (!FaultLeaks.FeltOn || s == null || v == null) return null;
            return v.driveDay == s.day && v.driveDay > 0 ? "you have had it out today" : null;
        }

        /// <summary>Can the player name what they felt right now? Only on the
        /// day of the drive, and not after a claim the seller called out.</summary>
        public static bool ClaimsOpen(LifeState s, Viewing v) =>
            FaultLeaks.FeltOn && s != null && v != null && v.car != null &&
            v.driveDay == s.day && v.shutDay != s.day;

        /// <summary>
        /// NAME WHAT YOU FELT: the player says one chip from the fixed list.
        ///   * TRUE - a fault on this car shows on that chip and the drive met
        ///     its condition: the seller owns up to it and the price comes down
        ///     by that fault's tier, as a find does (Reprice). The part is NOT
        ///     named: the fault stays hidden; the visit remembers it as felt.
        ///     A fault already found or already felt moves nothing.
        ///   * FALSE - nothing the car showed on that drive: the seller says it
        ///     drove fine, and that is the end of haggling for the day.
        /// Returns the line to show.
        /// </summary>
        public static string Claim(LifeState s, Viewing v, int chip)
        {
            if (!ClaimsOpen(s, v)) return "there is nothing to talk about";
            if (chip < 0 || chip >= FaultSymptoms.Chips.Length) return "say what you felt";
            int bit = 1 << chip;
            if ((v.saidChips & bit) != 0) return "you have said that already";
            v.saidChips |= bit;
            if (v.felt == null) v.felt = new List<string>();

            CarFault match = null;
            bool showedAtAll = false;
            foreach (var f in v.car.faults)
            {
                if (f == null || !FaultSymptoms.Showed(f.id, chip, v.driveConds)) continue;
                showedAtAll = true;
                if (FaultView.Known(f) || v.felt.Contains(f.id)) continue;
                match = f;
                break;
            }
            string said = FaultSymptoms.Chips[chip].ToLowerInvariant();
            if (!showedAtAll)
            {
                v.shutDay = s.day;
                v.haggled = true;
                return "\"" + said + "? It drove fine for me.\" They will not haggle any more today";
            }
            if (match == null)
                return "\"" + said + " - yes, we went over that.\" Nothing new";
            // By that fault's tier, from where the conversation stands (a
            // haggle already won is not given back), never below the floor:
            // the one rule for whatever comes out (ComeDown).
            int was = Reprice(v);
            v.felt.Add(match.id);
            int off = ComeDown(v, was);
            v.haggled = false;   // new information, new conversation
            return "\"" + said + " - fair enough.\" " + (off > 0
                ? "Down to " + MenuKit.Money(v.offerPrice) + " (" + MenuKit.Money(off) + " off)"
                : "The price stays at " + MenuKit.Money(v.offerPrice));
        }

        // ---- asking for access, and what a "no" is worth ----

        /// <summary>How often a private seller turns each request down. Rolled
        /// once per visit and remembered — a seller is a person, not a slot
        /// machine.</summary>
        const float StandsRefuseChance = 0.28f;
        const float DriveRefuseChance = 0.25f;

        /// <summary>
        /// "Mind if I get it up on stands?" True = go ahead. A dealership
        /// always says yes — it is their hoist and their salesman standing
        /// beside it; the whole mechanic exists on the driveway, where the
        /// stranger holding the jack is you. (With no jack of your own there
        /// is nothing to ask for: LifeHomeScreen.BenchFoot.)
        ///
        /// A refusal banks LEVERAGE and reopens the haggle: a car you were
        /// not allowed underneath is a car priced on trust, and saying so is
        /// the counter-offer.
        /// </summary>
        public static bool AskStands(LifeState s, Viewing v)
        {
            if (v == null) return false;
            if (v.source == "lot") return true;
            if (v.standsAsked) return !v.standsRefused;
            v.standsAsked = true;
            if (Random.value < StandsRefuseChance)
            {
                v.standsRefused = true;
                v.leverage++;
                v.haggled = false;   // new information, new conversation
                return false;
            }
            return true;
        }

        /// <summary>"Can I take it round the block?" Same shape as
        /// <see cref="AskStands"/>. The dealership hands the keys over (the
        /// salesman rides along); a private seller may not, and that no is
        /// worth money in the haggle for the same reason: 21 of the 36 used
        /// faults only show up at speed, and you were just refused the only
        /// way to find them.</summary>
        public static bool AskTestDrive(LifeState s, Viewing v)
        {
            if (v == null) return false;
            if (TowOnly(v) != null) return false;   // (no favour refused: no leverage)
            if (v.source == "lot") { v.driveAsked = true; return true; }
            if (v.driveAsked) return !v.driveRefused;
            v.driveAsked = true;
            if (Random.value < DriveRefuseChance)
            {
                v.driveRefused = true;
                v.leverage++;
                v.haggled = false;   // new information, new conversation
                return false;
            }
            return true;
        }

        /// <summary>Talk them down. The base numbers are the monolith's — 30%
        /// flat refusal, otherwise 5-20% off, NOT gated on having found
        /// anything: some sellers just want the car gone. Two amendments:
        /// LEVERAGE (each access refusal makes a rebuff rarer and the cut
        /// deeper — see <see cref="Viewing.leverage"/>), and NEW CARS at the
        /// dealership, where the sticker is the sticker and the salesman has a
        /// manager to hide behind: refusal is likelier and the movement is
        /// 2-8%, which on a new-car price is still real money.</summary>
        public static string Haggle(LifeState s, Viewing v)
        {
            if (v == null) return "nothing to haggle over";
            if (v.haggled) return "they have made their best offer today";
            v.haggled = true;

            var listing = ListingFor(s, v);
            bool isNew = listing != null && listing.isNew;
            if (isNew)
            {
                if (Random.value < 0.55f) return "the salesman spreads his hands — sticker is sticker";
                float newDisc = 0.92f + Random.value * 0.06f;
                int wasNew = v.offerPrice;
                v.offerPrice = Mathf.Max(200, Mathf.RoundToInt(v.offerPrice * newDisc));
                return "he 'talks to his manager' — " + MenuKit.Money(v.offerPrice) +
                       " (" + MenuKit.Money(wasNew - v.offerPrice) + " off)";
            }

            float refuse = Mathf.Max(0.05f, 0.30f - 0.12f * v.leverage);
            if (Random.value < refuse) return "they will not budge on the price";
            float disc = 0.80f + Random.value * 0.15f - 0.04f * Mathf.Min(v.leverage, 3);
            int was = v.offerPrice;
            v.offerPrice = Mathf.Max(200, Mathf.RoundToInt(v.offerPrice * Mathf.Max(0.68f, disc)));
            if (v.shell)
            {
                v.offerPrice = Mathf.Max(v.offerPrice, Shells.Floor(v.car));   // life152: a seller knows what one is worth when it is done
                if (v.offerPrice >= was) { v.offerPrice = was; return "they will not budge on the price"; }
            }
            string line = "down to " + MenuKit.Money(v.offerPrice) +
                          " (" + MenuKit.Money(was - v.offerPrice) + " off)";
            if (v.leverage > 0)
                line += " — 'fine, since you couldn't check it over'";
            return line;
        }

        /// <summary>The most one fault takes off a seller's price: this many times its repair (the price
        /// beside it on the seller's page). Only with <see cref="RepairCap"/> on.</summary>
        public const int CutRepairs = 3;
        /// <summary>12-23, the owner is asked: a $160 leak takes $1,958 off a $9,788 car by the table alone.
        /// OFF = the table alone, as it was.</summary>
        public static bool RepairCap = false;

        /// <summary>The share one fault leaves of <paramref name="price"/>, what the car stands at before it:
        /// its tier's (8, 20, 35 or 60 % off), with the cap on never more off than <see cref="CutRepairs"/>
        /// repairs. A fault with no repair price keeps the table.</summary>
        static float Leaves(CarFault f, float price)
        {
            float table = FaultCatalog.TierPriceMult(FaultCatalog.TierOf(f.id));
            return !RepairCap || f.cost <= 0 || price <= 0f ? table : Mathf.Max(table, 1f - CutRepairs * f.cost / price);
        }

        /// <summary>
        /// The asking price less what is now openly wrong with it.
        ///
        /// Only DIAGNOSED faults count, which is the asymmetry the whole visit
        /// runs on: a fault the seller has not admitted to and you have not
        /// found is a fault you are paying full price for. Compounded rather
        /// than summed, and floored, so four small problems cannot make a car
        /// free.
        /// </summary>
        public static int Reprice(Viewing v)
        {
            if (v == null) return 0;
            float mult = 1f;
            if (v.car != null && !v.shell)
                foreach (var f in v.car.faults)
                {
                    // R0b: the advert's own problem is already in the asking
                    // price (the paper took 45% off for it), so the seller does
                    // not take it off twice - now that "Bad transmission" is
                    // the gearbox row and not a random one, counting it again
                    // would halve the offer.
                    if (f == null || (FaultLeaks.UsedIdsOn && f.cause == FaultCause.Seller)) continue;
                    // What the player broke himself under it is no reason for the seller to come down.
                    if (f.cause == FaultCause.Workmanship) continue;
                    // R0b: a fault the seller owned up to after NAME WHAT YOU
                    // FELT prices like a find, unnamed.
                    if (FaultView.Known(f) || (v.felt != null && v.felt.Contains(f.id)))
                        mult *= Leaves(f, v.askPrice * mult);
                }
            // A SHELL (life152): that it does not run and what everybody sees is in the price. What he finds inside takes its own
            // repair off, down to a third.
            int found = 0;
            if (v.shell && v.car != null)
                foreach (var f in v.car.faults) if (f != null && f.cause == FaultCause.PreviousOwner && FaultView.Known(f)) found += f.cost;
            int price = v.shell ? Mathf.Min(v.askPrice, Mathf.Max(200, v.askPrice - found, Mathf.RoundToInt(v.askPrice * 0.35f))) : Mathf.Max(200, Mathf.RoundToInt(v.askPrice * Mathf.Max(0.35f, mult)));
            // ON THE DEALER'S LOT the salesman's price follows the standing with
            // the dealership (round RELATIONS); a private seller has none.
            return v.source == "lot" ? Relations.PriceNow("dealer", price) : price;
        }

        /// <summary>Known problems, for the screen. Counted rather than listed
        /// when the caller only wants a headline. The one gate: FaultView.</summary>
        public static int KnownFaults(Viewing v) => v != null ? FaultView.KnownCount(v.car) : 0;

        /// <summary>
        /// Buy it. Returns null on success or the reason it was refused.
        ///
        /// The phantom BECOMES the owned car — id and all — rather than being
        /// copied into a fresh one. That is what carries everything you found
        /// (diagnosed) and everything you missed (still hidden) home with the
        /// car, and it is why nothing here calls Inspection.SeedHidden: the
        /// problems were rolled the day you went to look.
        /// </summary>
        public static string Adopt(LifeState s, Viewing v, CarMarket.FinanceOption opt)
        {
            if (s == null || v == null || v.car == null) return "no car";
            if (s.cars.Count >= Room.GarageSlots(s)) return "garage full (" + Room.GarageSlots(s) + ")";
            int price = v.offerPrice;
            if (opt.isCash) opt.downPayment = price;
            else opt.downPayment = Mathf.Min(opt.downPayment, price);
            if (s.money < opt.downPayment) return "need " + MenuKit.Money(opt.downPayment);

            s.money -= opt.downPayment;
            var car = v.car;
            car.paidPrice = price;
            car.shellIn = v.shell ? Mathf.Max(1, price) : 0;   // life152
            // A real instance id at last. The "view#" prefix exists so nothing
            // can mistake a phantom for a car in the garage, and the moment it
            // IS one, that has to stop being true — the id is what every loan,
            // fault repair and inspection latch keys off.
            car.id = car.specId + "#" + (s.day * 1000 + s.cars.Count + Random.Range(0, 999));
            // The latches were taken against the old id and mean nothing now.
            // Left alone they would tell the garage that today's inspection is
            // already open on a car the player has only just bought.
            car.inspectDay = -1;
            car.floorCheckedDay = -1;
            car.proInspectDay = -1;
            car.inspectedSubs.Clear();
            s.cars.Add(car);
            if (string.IsNullOrEmpty(s.activeCar)) s.activeCar = car.id;

            if (!opt.isCash && opt.months > 0)
            {
                s.carLoans.Add(new CarLoan
                {
                    carId = car.id,
                    principal = price - opt.downPayment,
                    monthlyPayment = opt.monthlyPayment,
                    monthsRemaining = opt.months,
                    apr = opt.apr,
                });
            }

            var listing = ListingFor(s, v);
            if (listing != null)
            {
                s.newspaper.Remove(listing);
                s.dealerLot.Remove(listing);
                s.yardShells?.Remove(listing);
            }
            s.viewings.Remove(v);
            if (car.noWheels && Toolbox.RaiseOf(s, car) == Toolbox.Raise.Ground) Toolbox.SetRaise(s, car, Toolbox.Raise.Stands);   // life152: a shell with no wheels stands on stands
            if (v.shell) s.calendarLog.Add(LifeRules.CarLine(s, car) + "does not run, a truck brought it home");
            s.calendarLog.Add(LifeRules.LogDate(s.day) + ": bought " + car.displayName + " " +
                              MenuKit.Money(opt.downPayment) + " down" +
                              (price < v.askPrice
                                  ? " (" + MenuKit.Money(v.askPrice - price) + " under the ad)"
                                  : ""));
            return null;
        }

        /// <summary>Finance quotes against the NEGOTIATED price rather than the
        /// advert's, so a deal you talked them into is a smaller loan and not
        /// just a smaller cash payment.</summary>
        public static List<CarMarket.FinanceOption> FinanceFor(LifeState s, Viewing v)
        {
            var listing = new CarListing
            {
                price = v != null ? v.offerPrice : 0,
                isNew = v != null && v.car != null && v.car.odoMiles < 100f,
            };
            var ways = CarMarket.FinanceOptions(s, listing);
            if (v != null && v.shell) ways.RemoveAll(o => !o.isCash);   // (no bank lends on a car that does not run)
            return ways;
        }

        /// <summary>Drop visits whose advert has gone. Called from the daily
        /// rollover beside the listing sweep — a phantom car for an advert
        /// nobody can reach is a car the save carries for ever.</summary>
        public static void Sweep(LifeState s)
        {
            if (s == null) return;
            s.viewings.RemoveAll(v => ListingFor(s, v) == null);
        }

        static string ProblemStat(string problem) =>
            problem.Contains("brake") || problem.Contains("windshield") ? "hp"
            : problem.Contains("transmission") || problem.Contains("Engine") ||
              problem.Contains("radiator") || problem.Contains("Oil") ? "engine" : "tires";
    }
}
