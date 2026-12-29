using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using PSXRacing.City;
using PSXRacing.LifeSim;
using PSXRacing.OnFoot;

namespace PSXRacing.Town
{
    /// <summary>
    /// GO AND SEE A CAR IN CHARLOTTE (LAB "cityvisit"; owner, 2026-12-26: "'go and see' car for inspection at houses or parking
    /// lots in Charlotte"). An advert names an address (<see cref="CitySpots"/>). He takes his own car, the map shows the way, the
    /// car stands on the drive or on the lot, he parks, gets out, walks round it, gets under it, talks, drives it, buys it or
    /// leaves. Everything he can do there is the visit's as it always was (<see cref="Viewings"/>, <see cref="Inspection"/>, the
    /// house menu's own pages: LifeHomeScreen.SpotPage.cs); what is new is where it happens.
    ///
    /// Nothing of it is baked and nothing under Scripts/City knows of it: the car is set down live on the tile that is there, on
    /// the first place round its point where all four wheels stand on a drive or a lot and nothing is in the way.
    ///
    /// One afternoon, one block: the visit is stamped when he gets out at the car, and the drive home pays for it
    /// (LifeRules.ApplyRaceResult, <see cref="PaidByTheDrive"/>). The test drive costs his own car nothing: while he is in the
    /// seller's, his own stands where he parked it, with its own miles, fuel and damage.
    /// </summary>
    public sealed class CityVisit : MonoBehaviour, ISpotHost
    {
        /// <summary>LAB row "cityvisit": off until the owner has seen it. OFF = the seller's lot of its own, as before.</summary>
        public static bool On = System.Environment.GetEnvironmentVariable("PSX_CITYVISIT") == "1";

        // ------------------------------------------------------------------ the errand
        static string errandKey;
        static bool arrived, done;
        public static CityVisit Here { get; private set; }

        /// <summary>He is out to see a car.</summary>
        public static bool Active => !string.IsNullOrEmpty(errandKey);
        /// <summary>He was there: the drive home is the end of that afternoon.</summary>
        public static bool PaidByTheDrive => Active && arrived;
        /// <summary>He sits in the seller's car.</summary>
        public static bool Driving => Here != null && Here.testing;
        /// <summary>For the loading screen: where to.</summary>
        public static string Title
        {
            get
            {
                var s = LifeSimManager.State;
                var spot = CitySpots.Of(s, Viewings.ListingFor(s, Viewings.ByKey(s, errandKey)));
                return spot != null ? "TO " + spot.Address : null;
            }
        }

        /// <summary>The HUD's line in the middle, or null.</summary>
        public static string Prompt { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Fresh()
        {
            Over();
            SceneManager.sceneLoaded -= Loaded;
            SceneManager.sceneLoaded += Loaded;
        }

        /// <summary>Off to see it: the city's scene is loaded next.</summary>
        public static void Begin(Viewing v) { errandKey = v != null ? v.key : null; arrived = done = false; }

        /// <summary>The house menu stands again: the visit is over, and what is to be said to the seller is said at his place. (Not
        /// when the menu comes up on that very page: the one car that cannot be changed back under him is driven from there.)</summary>
        public static void AtHome(LifeState s, string page)
        {
            var v = s != null ? Viewings.ByKey(s, s.activeViewing) : null;
            if (v != null && (Active || v.inCity) && page != "viewing") s.activeViewing = "";
            Over();
        }

        /// <summary>He is home again (or never left).</summary>
        public static void Over() { errandKey = null; arrived = done = false; Prompt = null; }

        /// <summary>The city stands: his car comes in on the street from home, before anything of the scene has started.</summary>
        static void Loaded(Scene scene, LoadSceneMode how)
        {
            Prompt = null;
            if (!Active || !RaceHandoff.FromLifeSim || !RaceHandoff.FreeRoam) return;
            var mode = CityMode.Instance;
            if (mode == null || mode.world == null || mode.player == null) return;
            var s = LifeSimManager.State;
            var v = Viewings.ByKey(s, errandKey);
            var spot = CitySpots.Of(s, Viewings.ListingFor(s, v));
            if (spot == null) { Over(); return; }
            // (CityMode.Start puts it into the lane of the street nearest to where the car stands now, that way round)
            var p = mode.player.transform.position;
            mode.player.TeleportTo(new Vector3(CitySpots.Entry.x, p.y, CitySpots.Entry.y), Quaternion.Euler(0f, CitySpots.EntryYaw, 0f));
            var go = new GameObject("CityVisit");
            Here = go.AddComponent<CityVisit>();
            Here.mode = mode; Here.world = mode.world; Here.player = mode.player; Here.spot = spot;
            Here.mouth = MouthOf(mode.world, spot);
        }

        // ------------------------------------------------------------------ the scene
        CityMode mode;
        CityWorld world;
        CarController player;
        /// <summary>Looked up every time: the state may have been read again from the save.</summary>
        Viewing visit => Viewings.ByKey(S, errandKey);
        CitySpot spot;
        /// <summary>Where the street lets him in: the map leads here.</summary>
        Vector2 mouth;
        ForecourtMode forecourt;

        Transform sellerSpot;
        FootTarget sellerHook;
        /// <summary>Where it stands, once it has been set down.</summary>
        public Vector3 SellerAt => sellerSpot != null ? sellerSpot.position : new Vector3(spot.car.x, 0f, spot.car.y);
        bool bought, tellHome;
        float nextLook;
        string notice;
        float noticeUntil;

        LifeState S => LifeSimManager.State;
        Vector2 Plan => new Vector2(player.transform.position.x, player.transform.position.z);
        float Away => Vector2.Distance(Plan, sellerSpot != null ? new Vector2(sellerSpot.position.x, sellerSpot.position.z) : spot.car);

        void Start()
        {
            forecourt = ForecourtMode.Instance != null ? ForecourtMode.Instance : FindFirstObjectByType<ForecourtMode>();
            ForecourtMode.OfferHere = Offer;
        }

        void OnDestroy()
        {
            if (Here == this) Here = null;
            if (ForecourtMode.OfferHere == Offer) ForecourtMode.OfferHere = null;
            if (page != null) StreetBack();
        }

        void Update()
        {
            if (mode == null || player == null) return;
            if (page != null && Time.frameCount - pageAt < 20) StreetAway();
            if (Time.time >= nextLook) { nextLook = Time.time + 0.25f; KeepCar(); }
            Prompt = null;
            if (!mode.Live || busy) return;
            if (testing) TickDrive();
            else if (tellHome && !ForecourtMode.OnFoot) { tellHome = false; Say("TO GO HOME: OPEN THE MENU, END DRIVE", 12f); }
            if (!arrived && ForecourtMode.OnFoot && Away < NearM) Arrive();
            if (Prompt == null) Prompt = Line();
        }

        void Say(string line, float seconds = 6f) { notice = line; noticeUntil = Time.time + seconds; }

        string Line()
        {
            if (ForecourtMode.OnFoot) return null;
            if (notice != null && Time.time < noticeUntil) return notice;
            if (testing || done || arrived || sellerSpot == null) return null;
            float d = Away;
            if (d > 90f) return null;
            // which side of him it is on, as he drives up
            Vector3 to = sellerSpot.position - player.transform.position; to.y = 0f;
            float a = Vector3.SignedAngle(Vector3.ProjectOnPlane(player.transform.forward, Vector3.up), to, Vector3.up);
            string side = Mathf.Abs(a) < 20f ? "AHEAD" : Mathf.Abs(a) > 150f ? "BEHIND YOU" : a < 0f ? "ON YOUR LEFT" : "ON YOUR RIGHT";
            return spot.IsLot ? "THE CAR IS ON THE LOT, " + side + "\nPARK NEAR IT AND GET OUT"
                              : "THE CAR IS IN THE DRIVE, " + side + "\nPARK ON THE DRIVE, OFF THE STREET";
        }

        /// <summary>For the map and its line at the top: where to now. False: nowhere.</summary>
        public static bool Cue(out string label, out Vector2 at)
        {
            label = ""; at = Vector2.zero;
            var h = Here;
            if (h == null || h.spot == null || (done && !h.testing)) return false;
            label = h.testing ? "BACK TO " + h.spot.Address : h.spot.Address;
            at = h.mouth;
            return !ForecourtMode.OnFoot;
        }

        // ------------------------------------------------------------------ getting out, and giving the keys back
        /// <summary>From here he may walk to it.</summary>
        const float NearM = 60f;
        const float KeysM = 35f;

        ForecourtMode.OutOffer Offer(CarController car)
        {
            var no = new ForecourtMode.OutOffer();
            bool was = offStreet; offStreet = false;
            if (busy || page != null || sellerSpot == null) return no;
            float d = Away;
            if (testing)
                return d < KeysM ? new ForecourtMode.OutOffer { offered = true, line = "GIVE THE KEYS BACK", instead = () => EndDrive(null) } : no;
            if (d > NearM) return no;
            // his car is in nobody's way while he walks: the traffic would wait behind it
            if (InTheRoad(was ? 1.3f : 1.7f))
                return new ForecourtMode.OutOffer { line = spot.IsLot ? "NOT IN THE STREET: PULL ONTO THE LOT" : "NOT IN THE STREET: PULL ONTO THE DRIVE" };
            offStreet = true;
            return new ForecourtMode.OutOffer { offered = true, line = "GET OUT AND WALK" };
        }
        /// <summary>He has been told that he may get out: a hand's breadth back on the slope does not take it from him again.</summary>
        bool offStreet;

        /// <summary>Is his car on the roadway? (Half a meter of its tail over the curb line is not.)</summary>
        bool InTheRoad(float half)
        {
            var t = player.transform;
            for (int i = 0; i < 4; i++)
            {
                Vector3 p = t.position + t.right * ((i & 1) == 0 ? 0.8f : -0.8f) + t.forward * (i < 2 ? half : -half) + Vector3.up * 1.5f;
                if (Physics.Raycast(p, Vector3.down, out var hit, 4f, GroundMask, QueryTriggerInteraction.Ignore) &&
                    hit.collider.gameObject.layer == CityWorld.RoadLayer && Street(world, new Vector2(p.x, p.z))) return true;
            }
            return false;
        }

        void Arrive()
        {
            arrived = true;
            Viewings.ArriveInPerson(S, visit);
            LifeSimManager.Save();
            Labels();
        }

        // ------------------------------------------------------------------ the seller's car
        const int GroundMask = (1 << 0) | (1 << CityWorld.RoadLayer);

        /// <summary>It stands as long as its tile does. It is set down as soon as that is there, streets away: nobody sees it come.</summary>
        void KeepCar()
        {
            bool tile = world.TileLive(spot.car);
            if (sellerSpot == null)
            {
                if (tile && Round()) SetDown();
                return;
            }
            bool show = tile && !testing;
            if (sellerSpot.gameObject.activeSelf != show) sellerSpot.gameObject.SetActive(show);
        }

        /// <summary>A stall is chosen when all of the car park stands, with the cars parked on it: its tiles do not all come in one
        /// frame. (Near by, with what there is.)</summary>
        bool Round()
        {
            if (!spot.IsLot || Away < 180f) return true;
            for (int k = 0; k < 4; k++)
                if (!world.TileLive(spot.car + new Vector2((k & 1) == 0 ? -46f : 46f, k < 2 ? -46f : 46f))) return false;
            return true;
        }

        void SetDown()
        {
            if (visit == null || visit.car == null) return;
            var spec = CarCatalog.Get(visit.car.specId);
            var def = CarShell.DefFor(spec);
            if (def == null) return;
            Physics.SyncTransforms();
            if (!FindPlace(world, spot, out var at, out var way, out string how)) Debug.LogWarning("[CityVisit] " + spot.Address + ": " + how);
            sellerSpot = new GameObject("SellerSpot").transform;
            sellerSpot.SetPositionAndRotation(at, way);
            int width = spec != null ? spec.widthMm : 0;
            // the paint it has on the page, on the test drive and in his garage later
            var shell = CarShell.Spawn(sellerSpot, def, Paint.SkinFor(visit.car, spec, def), out Vector3 roof, widthMm: width, spec: spec);
            CarShell.Dress(shell, def, spec, width, visit.car);

            var focus = new GameObject("Focus").transform;
            focus.SetParent(sellerSpot, false);
            focus.localPosition = roof;
            var hook = new GameObject("SellerCar");
            hook.transform.SetParent(sellerSpot, false);
            sellerHook = hook.AddComponent<FootTarget>();
            sellerHook.range = 4.8f;
            sellerHook.focus = focus;
            sellerHook.ignoreRoot = sellerSpot;
            sellerHook.title = visit.car.displayName.ToUpperInvariant();
            Labels();
        }

        /// <summary>A street's pavement, as the map has it. (The road layer alone does not say it: the car parks are laid on it too.)</summary>
        static bool Street(CityWorld world, Vector2 p)
        {
            var map = world != null ? world.Map : null;
            if (map == null || !map.NearestRoadPoint(p, 40f, false, out int ei, out float at, out float dist)) return false;
            var e = map.edges[ei];
            var t = e.TangentAt(at); var off = p - e.PointAt(at);
            return dist < e.PaveEdgeM(at, off.x * t.y - off.y * t.x > 0f ? 1 : -1) + 0.3f;
        }

        /// <summary>The way in: a car park's own entrance, the nearest one the map knows; at a house the end of its drive.</summary>
        public static Vector2 MouthOf(CityWorld world, CitySpot spot)
        {
            var map = world != null ? world.Map : null;
            if (!spot.IsLot || map == null || map.lotEntrances == null) return spot.mouth;
            var best = spot.mouth; float near = 110f * 110f;
            foreach (var le in map.lotEntrances)
            {
                if (le.edge < 0 || le.edge >= map.edges.Length) continue;
                var e = map.edges[le.edge];
                var p = e.PointAt(le.s); float d = (p - spot.car).sqrMagnitude;
                if (d >= near) continue;
                near = d;
                var t = e.TangentAt(le.s);
                best = p + new Vector2(-t.y, t.x) * (le.side * (e.PaveEdgeM(le.s, -le.side) + 1.5f));
            }
            return best;
        }

        const float StallStep = 2.74f, StallDeep = 5.49f;

        /// <summary>A painted stall of the car park, the nearest free one to the point, the nose to the aisle.</summary>
        static bool Stall(CityWorld world, CitySpot spot, float y, out Vector3 at, out Quaternion way, out string how)
        {
            at = default; way = Quaternion.identity; how = null;
            var map = world.Map;
            if (map == null || map.lots == null) return false;
            var tries = new List<(float d, Vector2 mid, Vector2 deep)>();
            foreach (var lot in map.lots)
            {
                if (lot.runFoot == null || lot.runN == null || spot.car.x < lot.box.x - 40f || spot.car.x > lot.box.z + 40f || spot.car.y < lot.box.y - 40f || spot.car.y > lot.box.w + 40f) continue;
                for (int r = 0; r < lot.runFoot.Length; r++)
                {
                    var u = lot.runU != null && r < lot.runU.Length ? lot.runU[r] : lot.u;
                    var deep = new Vector2(-u.y, u.x);
                    for (int k = 0; k < lot.runN[r]; k++)
                    {
                        var mid = lot.runFoot[r] + u * ((k + 0.5f) * StallStep) + deep * (StallDeep * 0.5f);
                        float d = (mid - spot.car).magnitude;
                        if (d < 45f) tries.Add((d, mid, deep));
                    }
                }
            }
            tries.Sort((a, b) => a.d.CompareTo(b.d));
            // he will drive it out of there himself: the nearest stall he can leave to either side in one sweep, else to one side, else the nearest
            int best = -1; float bestD = 0f; Vector3 bestAt = default; Quaternion bestWay = Quaternion.identity; string bestHow = null;
            foreach (var (d, mid, deep) in tries)
                for (int k = 0; k < 2 && best < 2 && (best < 1 || d < bestD + 12f); k++)
                {
                    var nose = k == 0 ? -deep : deep;
                    // four meters of free asphalt before it: that is the aisle's side
                    if (!Paved(world, mid + nose * 7f, y) || !Stands(world, spot, mid, Mathf.Atan2(nose.x, nose.y) * Mathf.Rad2Deg, y, true, out at, out way)) continue;
                    if (Physics.CheckBox(at + way * new Vector3(0f, 1f, 5.6f), new Vector3(1f, 0.6f, 2.4f), way, 1 << CityWorld.SolidLayer, QueryTriggerInteraction.Ignore)) continue;
                    int outs = (SweepsOut(world, at, way, 1f) ? 1 : 0) + (SweepsOut(world, at, way, -1f) ? 1 : 0);
                    if (outs <= best) continue;
                    best = outs; bestD = d; bestAt = at; bestWay = way;
                    bestHow = "a stall " + d.ToString("0.0") + " m from its point, " + (outs == 2 ? "out of it to either side" : outs == 1 ? "out of it to one side" : "NO WAY OUT IN ONE SWEEP");
                }
            at = bestAt; way = bestWay; how = bestHow;
            return best >= 0;
        }

        /// <summary>Forwards out of the stall, round into the aisle on a 6 m circle and a car's length along it: nothing in the way, asphalt all the way.</summary>
        static bool SweepsOut(CityWorld world, Vector3 at, Quaternion way, float side)
        {
            const float Radius = 6f, Axle = 1.25f, Step = 0.9f;
            Vector3 nose = Vector3.ProjectOnPlane(way * Vector3.forward, Vector3.up).normalized;
            for (float straight = 1f; straight <= 5f; straight += 1f)
            {
                Vector3 rear = at - nose * Axle; float turned = 0f, gone = 0f; bool free = true;
                while (free && gone < straight + Radius * Mathf.PI * 0.5f + 5f)
                {
                    bool round = gone >= straight && turned < 90f;
                    if (round) turned += Step / Radius * Mathf.Rad2Deg;
                    var q = Quaternion.AngleAxis(side * turned, Vector3.up); Vector3 f = q * nose;
                    rear += f * Step; gone += Step;
                    Vector3 mid = rear + f * Axle, tip = mid + f * 2f;
                    free = Paved(world, new Vector2(tip.x, tip.z), at.y) && Down(mid, at.y, out Vector3 on, out var hit) && hit.collider.gameObject.layer == CityWorld.RoadLayer &&
                           !Physics.CheckBox(new Vector3(mid.x, on.y + 1f, mid.z), new Vector3(1.15f, 0.6f, 2.4f), Quaternion.LookRotation(f), 1 << CityWorld.SolidLayer, QueryTriggerInteraction.Ignore);
                }
                if (free) return true;
            }
            return false;
        }

        static bool Paved(CityWorld world, Vector2 p, float y) =>
            Down(new Vector3(p.x, y, p.y), y, out _, out var hit) && hit.collider != null && hit.collider.gameObject.layer == CityWorld.RoadLayer && !Street(world, p);

        /// <summary>
        /// The place for the car: round its point, nearest first, where all four corners and the middle are on a drive (never the
        /// roadway, never the lawn), nearly level, with nothing standing in it; on a car park a stall. When there is none, the point
        /// itself.
        /// </summary>
        public static bool FindPlace(CityWorld world, CitySpot spot, out Vector3 at, out Quaternion way, out string how)
        {
            float half = spot.IsLot ? 26f : 4f, step = spot.IsLot ? 1.5f : 0.5f;
            int n = Mathf.RoundToInt(half / step);
            var tries = new List<Vector2>();
            for (int i = -n; i <= n; i++) for (int j = -n; j <= n; j++) tries.Add(new Vector2(i, j) * step);
            tries.Sort((a, b) => a.sqrMagnitude.CompareTo(b.sqrMagnitude));
            float[] turns = spot.IsLot ? new[] { 0f, 180f } : new[] { 0f, -8f, 8f, -16f, 16f };
            groundMats = world.materials;
            if (groundMats == null) { var kit = CityKit.Get(); groundMats = kit != null ? kit.slots : null; }
            hardOf = null;
            float y = GuessY(world, spot.car);
            if (spot.IsLot && Stall(world, spot, y, out at, out way, out how)) return true;
            // it has to leave him room for his own car between it and the street, and a way all round it on foot. In that order: the first
            // place that has both, else the one with the room, else the first at all
            bool any = false; int rank = -1; float first = 0f, turnedBy = 0f; Vector3 stand = default; Quaternion turned = Quaternion.identity; how = null;
            foreach (var off in tries)
            {
                if (any && off.magnitude > first + 2.5f) break;
                foreach (float turn in turns)
                {
                    if (any && turn != turnedBy || !Stands(world, spot, spot.car + off, spot.yaw + turn, y, true, out at, out way)) continue;
                    if (!any) { any = true; first = off.magnitude; turnedBy = turn; }
                    bool room = RoomBefore(world, at, way);
                    string wall = room || rank < 1 ? NoWayRound(at, way) : "";
                    int worth = (room ? 2 : 0) + (wall == null ? 1 : 0);
                    if (worth > rank)
                    {
                        rank = worth; stand = at; turned = way;
                        how = off.magnitude.ToString("0.0") + " m from its point, turned " + turn.ToString("0") + (room ? "" : ", no room before it for his own car") + (wall == null ? "" : ", no way all round it (" + wall + ")");
                    }
                    if (rank == 3) { at = stand; way = turned; return true; }
                    break;
                }
            }
            if (any) { at = stand; way = turned; return true; }
            Stands(world, spot, spot.car, spot.yaw, y, false, out at, out way);
            how = "no free place on the drive; set down on its point";
            return false;
        }

        static float GuessY(CityWorld world, Vector2 p)
        {
            var map = world != null ? world.Map : null;
            return map != null && map.NearestRoadPoint(p, 200f, false, out int e, out float s, out _) ? map.edges[e].YAt(s) : 0f;
        }

        const float HalfL = 2.35f, HalfW = 0.9f;

        static bool Stands(CityWorld world, CitySpot spot, Vector2 p, float yaw, float y, bool strict, out Vector3 at, out Quaternion way)
        {
            var flat = Quaternion.Euler(0f, yaw, 0f);
            Vector3 f = flat * Vector3.forward, r = flat * Vector3.right, mid = new Vector3(p.x, y, p.y);
            at = mid; way = flat;
            // on a car park its asphalt, at a house the drive's concrete
            bool Down(Vector3 q, float from, bool fit, out Vector3 on)
            {
                if (!CityVisit.Down(q, from, out on, out var hit)) return false;
                if (!fit) return true;
                bool road = hit.collider.gameObject.layer == CityWorld.RoadLayer;
                return road ? !Street(world, new Vector2(q.x, q.z)) : !spot.IsLot && Hard(hit);
            }
            if (!Down(mid, y, strict, out Vector3 c)) return false;
            at = c;
            if (!Down(mid + f * HalfL - r * HalfW, y, strict, out Vector3 fl) | !Down(mid + f * HalfL + r * HalfW, y, strict, out Vector3 fr) |
                !Down(mid - f * HalfL - r * HalfW, y, strict, out Vector3 bl) | !Down(mid - f * HalfL + r * HalfW, y, strict, out Vector3 br)) return false;
            Vector3 front = (fl + fr) * 0.5f, back = (bl + br) * 0.5f, up = Vector3.Cross(front - back, (fr + br - fl - bl) * 0.5f).normalized;
            if (up.y < 0f) up = -up;
            at = new Vector3(c.x, (front.y + back.y) * 0.5f, c.z);
            way = Quaternion.LookRotation(front - back, up);
            if (!strict) return true;
            // on one plane: not half over a step, not on a bank
            if (up.y < 0.985f || Mathf.Abs(c.y - at.y) > 0.12f || Mathf.Abs((fl.y + br.y) - (fr.y + bl.y)) > 0.24f) return false;
            return !Physics.CheckBox(at + up * 0.95f, new Vector3(1.05f, 0.7f, 2.6f), way, GroundMask & ~(1 << CityWorld.RoadLayer) | (1 << CityWorld.SolidLayer), QueryTriggerInteraction.Ignore);
        }

        /// <summary>Is there room for his own car between it and the street, nose to nose, a door's breadth apart?</summary>
        static bool RoomBefore(CityWorld world, Vector3 at, Quaternion way)
        {
            for (int i = 0; i < 4; i++)
            {
                Vector3 p = at + way * new Vector3((i & 1) == 0 ? 0.8f : -0.8f, 0f, 5.7f + (i < 2 ? 1.7f : -1.7f));
                if (Street(world, new Vector2(p.x, p.z))) return false;
            }
            return true;
        }

        /// <summary>What is in the way of a man who walks all round it (a grown man's breadth, and no step he cannot take); null: nothing.</summary>
        static string NoWayRound(Vector3 at, Quaternion way)
        {
            const float R = 0.32f, W = HalfW + 0.75f, L = HalfL + 0.75f;
            int solids = GroundMask & ~(1 << CityWorld.RoadLayer) | (1 << CityWorld.SolidLayer);
            for (int i = 0; i < 4; i++)
            {
                float x = i < 2 ? (i == 0 ? -W : W) : 0f, z = i < 2 ? 0f : (i == 2 ? -L : L);
                var half = i < 2 ? new Vector3(R, 0.45f, L + R) : new Vector3(W + R, 0.45f, R);
                if (Physics.CheckBox(at + way * new Vector3(x, 1f, z), half, way, solids, QueryTriggerInteraction.Ignore)) return Sides[i];
            }
            for (int i = 0; i < 8; i++)
            {
                var p = at + way * new Vector3(i < 3 ? -W : i < 6 ? W : 0f, 0f, i == 6 ? -L : i == 7 ? L : (i % 3 - 1) * L);
                if (!Down(p, at.y, out Vector3 on, out _) || Mathf.Abs(on.y - p.y) > 0.3f) return "a step, " + Sides[i < 3 ? 0 : i < 6 ? 1 : i - 4];
            }
            return null;
        }
        static readonly string[] Sides = { "left", "right", "behind", "before" };

        static bool Down(Vector3 p, float y, out Vector3 at, out RaycastHit hit)
        {
            at = p;
            if (!Physics.Raycast(new Vector3(p.x, y + 40f, p.z), Vector3.down, out hit, 90f, GroundMask, QueryTriggerInteraction.Ignore)) return false;
            at = hit.point;
            return true;
        }

        static Renderer hardOf;
        static Material[] hardMats;
        static Mesh hardMesh;
        /// <summary>What the city's surfaces are drawn with (as CityWorld itself looks them up).</summary>
        static Material[] groundMats;
        /// <summary>Is this bit of the ground paved? By what the triangle is drawn with: the lawns, the beds and the water are not.</summary>
        static bool Hard(RaycastHit hit)
        {
            var mc = hit.collider as MeshCollider;
            // (the tile's own ground: not the roof of a shed or a deck)
            if (mc == null || hit.triangleIndex < 0 || !mc.name.StartsWith("Ground")) return false;
            var mr = mc.GetComponent<Renderer>();
            if (mr == null) return false;
            if (mr != hardOf) { hardOf = mr; hardMats = mr.sharedMaterials; hardMesh = mc.sharedMesh; }
            if (hardMesh == null) return false;
            int at = hit.triangleIndex * 3;
            for (int i = 0; i < hardMesh.subMeshCount && i < hardMats.Length; i++)
            {
                var d = hardMesh.GetSubMesh(i);
                if (at < d.indexStart || at >= d.indexStart + d.indexCount) continue;
                return hardMats[i] != null && !Soft(hardMats[i]);
            }
            return false;
        }

        static bool Soft(Material m)
        {
            var slots = groundMats;
            if (slots == null) return false;
            foreach (var slot in new[] { CityMeshes.Slot.Ground, CityMeshes.Slot.MedianBed, CityMeshes.Slot.Water })
            {
                int i = (int)slot;
                var k = i < slots.Length ? slots[i] : null;
                if (k != null && (m == k || m == SeasonDress.Substitute(k))) return true;
            }
            return false;
        }

        /// <summary>It does not pull away: a truck brings it (Viewings.TowOnly).</summary>
        bool towed;

        /// <summary>What he reads when he stands at it: as on the seller's lot, and whose it is.</summary>
        void Labels()
        {
            if (sellerHook == null) return;
            var h = sellerHook;
            var listing = visit != null && visit.car != null ? Viewings.ListingFor(S, visit) : null;
            if (listing != null) { h.title = visit.car.displayName.ToUpperInvariant(); seller = CitySpots.Seller(listing); towed = Viewings.TowOnly(visit) != null; }
            // (bought, the visit is off the books: the car keeps its name)
            if (bought)
            {
                h.detail = "Yours. " + (towed ? "The tow truck" : Name(false)) + " brings it over: it stands in your garage.";
                h.action = h.action2 = ""; h.onUse = h.onUse2 = null;
            }
            else if (listing == null)
            {
                h.detail = "The ad is gone.";
                h.action = h.action2 = ""; h.onUse = h.onUse2 = null;
            }
            else
            {
                int known = Viewings.KnownFaults(visit);
                h.detail = listing.odoMiles.ToString("N0") + " mi   ·   asking " + MenuKit.Money(visit.askPrice) +
                           (visit.offerPrice < visit.askPrice ? "   ·   they will take " + MenuKit.Money(visit.offerPrice) : "") +
                           (known > 0 ? "   ·   " + known + " known problem" + (known == 1 ? "" : "s") : visit.lookedOver ? "   ·   nothing found yet" : "");
                h.action = "TALK TO " + Name(true);
                h.verb = "TALK";
                h.onUse = () => Open("viewing");
                h.action2 = "GET UNDER IT";
                h.verb2 = "INSPECT";
                h.onUse2 = Under;
            }
            forecourt?.Screen?.Invalidate();
        }

        string seller = "THE SELLER";
        /// <summary>"MRS. PRUITT", or in a sentence "Mrs. Pruitt".</summary>
        string Name(bool capitals)
        {
            string n = seller;
            if (capitals) return n;
            var words = n.ToLowerInvariant().Split(' ');
            for (int i = 0; i < words.Length; i++) if (words[i].Length > 0 && (i == 0 || n != "THE SELLER")) words[i] = char.ToUpperInvariant(words[i][0]) + words[i].Substring(1);
            return string.Join(" ", words);
        }

        void Under()
        {
            if (visit == null || visit.car == null) return;
            if (!Inspection.OpenToday(S, visit.car) && SkipPrompt.Ask(S, 1, SkipPrompt.Takes("THE INSPECTION", "INSPECT ANYWAY", "bench"), Under)) return;
            S.activeViewing = visit.key;
            Inspection.Enter(S, visit.car);
            LifeSimManager.Save();
            Open("inspect");
        }

        // ------------------------------------------------------------------ the pages
        /// <summary>Over everything the city draws, under the pause menu.</summary>
        public const int Order = 145;
        LifeHomeScreen page;
        int pageAt;
        static int closedAt = -1;
        readonly List<Canvas> hidden = new List<Canvas>();
        Camera eye;
        int eyeSees;

        /// <summary>The keys are the page's (and were, in the frame it closed): the pause menu stands back.</summary>
        public static bool HasKeys => (Here != null && (Here.page != null || Here.busy)) || closedAt == Time.frameCount;

        void Open(string tab, string say = null)
        {
            if (page != null || visit == null) return;
            forecourt?.Hold(true);
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            S.activeViewing = visit.key;
            pageAt = Time.frameCount;
            eye = Camera.main;
            if (eye != null) { eyeSees = eye.cullingMask; eye.cullingMask = 0; }
            page = LifeHomeScreen.AtSpot(this, transform, Order, tab, visit.car.id, say);
            StreetAway();
        }

        /// <summary>What the city draws on the window would stand over the page; the first frames look again.</summary>
        void StreetAway()
        {
            foreach (var c in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
                if (c.isRootCanvas && c.enabled && c.renderMode == RenderMode.ScreenSpaceOverlay && c.sortingOrder < Order) { c.enabled = false; hidden.Add(c); }
        }

        void StreetBack()
        {
            if (page != null) { page.gameObject.SetActive(false); Destroy(page.gameObject); }
            page = null;
            closedAt = Time.frameCount;
            foreach (var c in hidden) if (c != null) c.enabled = true;
            hidden.Clear();
            if (eye != null) eye.cullingMask = eyeSees;
            eye = null;
        }

        void ISpotHost.Close(string to)
        {
            if (page == null) return;
            StreetBack();
            if (to == "garage" && string.IsNullOrEmpty(S.activeViewing)) { bought = true; done = true; }
            else if (string.IsNullOrEmpty(S.activeViewing)) done = true;   // walked away (the visit itself is kept: he may talk again)
            LifeSimManager.Save();
            forecourt?.Hold(false);
            Labels();
            tellHome = done;
        }

        void ISpotHost.Say(string line) => forecourt?.Screen?.Toast(line);

        // ------------------------------------------------------------------ the test drive
        bool testing, busy;
        string ownId;
        Vector3 ownAt; Quaternion ownWay;
        float ownTemp;
        CollisionResponder.LegRecord ownLeg;
        Transform ownSpot;
        float drivenBefore, driftBefore, testM, testDrift, outSince, stuckSince;
        bool rung;

        /// <summary>He rings after five minutes, or when it is five kilometers off; three minutes later he comes for it.</summary>
        const float RingAfterS = 300f, FetchAfterS = 180f, TooFarM = 5000f;

        /// <summary>He has the keys (the page asked, as always). The seller's car takes the place of his own under him: his own stands
        /// where he parked it.</summary>
        void ISpotHost.TestDrive(Viewing v)
        {
            if (busy || testing || v == null || v.car == null) return;
            StreetBack();
            forecourt?.Hold(false);
            var own = S.FindCar(RaceHandoff.CarId);
            // The one car without a sheet of figures cannot be put back under him: that drive starts from the house, as before.
            if (own == null || CarCatalog.Get(own.specId ?? "") == null || CarCatalog.Get(v.car.specId) == null || Applier() == null || forecourt == null)
            {
                S.activeViewing = v.key;
                TownExit.GoHome(player, "viewing", commute: false);
                return;
            }
            StartCoroutine(TakeKeys(v));
        }

        static RaceHandoffApplier Applier() => FindFirstObjectByType<RaceHandoffApplier>();

        IEnumerator TakeKeys(Viewing v)
        {
            busy = true;
            yield return Dark(true);
            ownId = RaceHandoff.CarId;
            var own = S.FindCar(ownId);
            ownAt = player.transform.position; ownWay = player.transform.rotation;
            var temp = player.GetComponent<EngineTemp>();
            ownTemp = temp != null ? temp.celsius : 0f;
            Bank(own);
            var resp = player.GetComponent<CollisionResponder>();
            if (resp != null) ownLeg = resp.TakeLeg();
            StandOwn(own);
            forecourt.SeatNow();
            testing = true;
            sellerSpot.gameObject.SetActive(false);
            RaceHandoff.TestDrive = true;
            RaceHandoff.TestDriveKey = v.key;
            Under(v.car);
            TestDriveFeel.Arm(player);
            SeatForTheDrive();
            drivenBefore = mode.MetersDriven; driftBefore = mode.DriftSeconds;
            outSince = Time.time; stuckSince = -1f; rung = false;
            LifeSimManager.Save();
            // the wheels find the road and the camera finds the car behind the dark
            for (float t = 0f; t < 0.5f; t += Time.deltaTime) yield return null;
            yield return Dark(false);
            busy = false;
            Say(Name(true) + " LETS YOU DRIVE IT\n" + (spot.IsLot ? "BRING IT BACK TO THE LOT" : "BRING IT BACK TO THE HOUSE"));
        }

        /// <summary>His own car, as it is, where he left it.</summary>
        void StandOwn(OwnedCar own)
        {
            var body = player.GetComponent<CarBody>();
            var def = body != null ? body.Def : null;
            if (def == null) return;
            var spec = CarCatalog.Get(own.specId);
            float mid = CarModelLibrary.Fit(def, CarModelLibrary.SpecGeometry.Of(spec)).P(def.colliderCenter).z;
            ownSpot = new GameObject("OwnCarParked").transform;
            ownSpot.SetPositionAndRotation(player.transform.TransformPoint(0f, 0f, mid), ownWay);
            CarShell.Spawn(ownSpot, def, body.skinIndex, out _, widthMm: spec != null ? spec.widthMm : 0, spec: spec, owned: own);
        }

        /// <summary>What his own car has been through on the way here goes onto its own record before another takes its place
        /// (the debug bench's rule: DebugCarOps.DriveCar).</summary>
        void Bank(OwnedCar own)
        {
            var tank = player.GetComponent<FuelTank>();
            if (tank != null) own.fuel = Mathf.Clamp(tank.percent, 0f, 100f);
            var resp = player.GetComponent<CollisionResponder>();
            if (resp != null && resp.Ledger != null) CrashBank.ApplyOutcome(own, resp.Ledger.Total);
            CrashStopGap.FoldDamage(player);
        }

        /// <summary>The car under him is this one from now on.</summary>
        void Under(OwnedCar car)
        {
            RaceHandoff.CarId = car.id;
            RaceHandoff.CarSpecId = car.specId ?? "";
            RaceHandoff.StartFuelPct = car.fuel;
            LifeHomeScreen.FillCarRequestFor(S, car);
            Applier().SwapCar();
            // (the seller's car has its own plate; the player's is found by its record among his cars, and that one is not among them)
            string plate = S.FindCar(car.id) == null ? PlateLamps.PlateOf(car) : "";
            foreach (var l in player.GetComponentsInChildren<CarLights>(true)) l.plateText = plate;
        }

        /// <summary>From a lot it leaves from its own place, or from the aisle beside his own car when that stands before it. From a
        /// drive his own car stands in its way: the seller has it out on the street.</summary>
        void SeatForTheDrive()
        {
            var map = world.Map;
            if (!spot.IsLot && map != null && (map.NearestRoadPoint(mouth, 90f, true, out int ei, out float at, out _) ||
                                               map.NearestRoadPoint(mouth, 300f, false, out ei, out at, out _)))
            {
                var e = map.edges[ei];
                var t = e.TangentAt(at);
                var off = spot.car - e.PointAt(at);
                bool along = e.oneway || t.x * off.y - t.y * off.x < 0f;   // the lane on the house's side
                foreach (float by in new[] { 0f, 9f, -9f, 18f, -18f, 27f, -27f })
                {
                    float s = RoadSide.ClearOfJunctions(world, e, Mathf.Clamp(at + by, 0f, e.length), along);
                    var q = RoadSide.LanePoint(e, s, along);
                    var pos = new Vector3(q.x, e.YAt(s) + 0.45f, q.y);
                    var way = RoadSide.Heading(e, s, along);
                    bool blocked = (pos - ownAt).sqrMagnitude < 36f ||
                                   Physics.CheckBox(pos + Vector3.up * 0.6f, new Vector3(1.2f, 0.5f, 3.5f), way, (1 << 2) | (1 << CityWorld.SolidLayer), QueryTriggerInteraction.Ignore);
                    if (blocked && by != -27f) continue;
                    player.TeleportTo(pos, way);
                    return;
                }
            }
            var mine = sellerSpot.InverseTransformPoint(ownAt);
            if (spot.IsLot && mine.z > 0f && mine.z < 13f && Mathf.Abs(mine.x) < 4f)
            {
                Physics.SyncTransforms();
                Vector3 ahead = sellerSpot.forward, right = sellerSpot.right;
                foreach (float deep in new[] { 6.5f, 8.5f, 5.5f })
                    foreach (float by in new[] { 7f, -7f, 9f, -9f, 12f, -12f, 15f, -15f })
                    {
                        // away from his own car, along the aisle
                        var p = sellerSpot.position + ahead * deep + right * (mine.x + by);
                        var nose = by > 0f ? right : -right;
                        if (!Stands(world, spot, new Vector2(p.x, p.z), Mathf.Atan2(nose.x, nose.z) * Mathf.Rad2Deg, p.y, true, out var on, out var turned)) continue;
                        if (Physics.CheckBox(on + turned * new Vector3(0f, 1f, 6f), new Vector3(1.1f, 0.6f, 3.4f), turned, (1 << 0) | (1 << CityWorld.SolidLayer), QueryTriggerInteraction.Ignore)) continue;
                        player.TeleportTo(on + Vector3.up * 0.2f, turned);
                        return;
                    }
            }
            player.TeleportTo(sellerSpot.position + Vector3.up * 0.2f, sellerSpot.rotation);
        }

        void TickDrive()
        {
            float gone = Time.time - outSince;
            if (!rung && (gone > RingAfterS || Away > TooFarM))
            {
                rung = true;
                outSince = Time.time - RingAfterS;
                Say("YOUR PAGER: \"WHERE ARE YOU WITH MY CAR?\"\n" + Name(true) + " WANTS IT BACK", 9f);
            }
            else if (rung && gone > RingAfterS + FetchAfterS)
            {
                visit.haggled = true; visit.shutDay = S.day;
                EndDrive(Name(true) + " CAME AND GOT THE CAR. THE PRICE STAYS WHERE IT IS TODAY");
                return;
            }
            // it stands and will not go on: no fuel, no engine
            var tank = player.GetComponent<FuelTank>();
            var temp = player.GetComponent<EngineTemp>();
            bool dead = (temp != null && temp.Seized) || (tank != null && tank.percent <= 0.01f);
            if (!dead || Mathf.Abs(player.speedKmh) > 2f) stuckSince = -1f;
            else if (stuckSince < 0f) stuckSince = Time.time;
            else if (Time.time - stuckSince > 6f) EndDrive("IT WOULD NOT GO ON. " + Name(true) + " CAME AND FETCHED YOU BOTH");
        }

        /// <summary>The pause menu's way out of the seller's car (the drive's leave row, RESTART). False: he is not in it.</summary>
        public static bool KeysBack()
        {
            if (Here == null || !Here.testing || Here.busy) return false;
            Here.EndDrive(null);
            return true;
        }

        void EndDrive(string line) { if (!busy && testing) StartCoroutine(HandBack(line)); }

        IEnumerator HandBack(string line)
        {
            busy = true;
            var input = player.GetComponent<PlayerCarInput>();
            if (input != null) input.inputEnabled = false;
            player.throttleInput = 0f; player.brakeInput = 1f;
            yield return Dark(true);
            player.brakeInput = 0f;
            Viewings.AfterDrive(S, visit);
            Back(true);
            // he stands by the driver's door of the car he came to see
            Vector3 beside = sellerSpot.position - sellerSpot.right * 1.7f + sellerSpot.forward * 0.2f;
            if (Physics.Raycast(beside + Vector3.up * 2f, Vector3.down, out var hit, 5f, GroundMask, QueryTriggerInteraction.Ignore)) beside = hit.point;
            var look = Vector3.ProjectOnPlane(sellerSpot.position - beside, Vector3.up);
            forecourt.BeginAfoot(beside + Vector3.up * 0.1f, Quaternion.LookRotation(look, Vector3.up));
            Labels();
            LifeSimManager.Save();
            for (float t = 0f; t < 0.3f; t += Time.deltaTime) yield return null;
            // straight back to the conversation: what he felt out there is worth money now
            Open("viewing", line ?? (FaultLeaks.FeltOn ? "DROVE IT: SAY WHAT YOU FELT" : "DROVE IT"));
            yield return Dark(false);
            busy = false;
        }

        /// <summary>His own car is under him again, where and as he left it.</summary>
        void Back(bool stays)
        {
            // from the far end of the city: the ground at the house first
            if (stays) { world.EnsureRing(ownAt, 1); world.EnsureRing(sellerSpot.position, 0); }
            testM += mode.MetersDriven - drivenBefore; testDrift += mode.DriftSeconds - driftBefore;
            var tank = player.GetComponent<FuelTank>();
            if (tank != null) visit.car.fuel = Mathf.Clamp(tank.percent, 0f, 100f);
            testing = false;
            var feel = player.GetComponent<TestDriveFeel>();
            if (feel != null) Destroy(feel);
            RaceHandoff.TestDrive = false;
            RaceHandoff.TestDriveKey = null;
            var own = S.FindCar(ownId);
            // (what was hit in the seller's car stays with the seller's car)
            var resp = player.GetComponent<CollisionResponder>();
            if (resp != null) resp.StartOverForNewCar();
            if (own != null) Under(own);
            CrashStopGap.Arm(player);
            if (resp != null) resp.PutLeg(ownLeg);
            var temp = player.GetComponent<EngineTemp>();
            if (temp != null && ownTemp > 0f) temp.celsius = ownTemp;
            if (ownSpot != null) Destroy(ownSpot.gameObject);
            ownSpot = null;
            player.TeleportTo(ownAt, ownWay);
            if (sellerSpot != null) sellerSpot.gameObject.SetActive(true);
        }

        /// <summary>He leaves the city from the seller's seat (hurt in a crash): the drive that is banked is his own car's.</summary>
        public static void Leaving()
        {
            if (Here == null || !Here.testing) return;
            Viewings.AfterDrive(Here.S, Here.visit);
            Here.Back(false);
        }

        /// <summary>The city has written down how far he drove: without the seller's miles.</summary>
        public static void Stamped()
        {
            if (Here == null || Here.testM <= 0f) return;
            RaceHandoff.MetersDriven = Mathf.Max(0f, RaceHandoff.MetersDriven - Here.testM);
            RaceHandoff.DriftSeconds = Mathf.Max(0f, RaceHandoff.DriftSeconds - Here.testDrift);
            Here.testM = Here.testDrift = 0f;
        }

        // ------------------------------------------------------------------ the dark between two seats
        Image dark;

        IEnumerator Dark(bool on)
        {
            if (dark == null)
            {
                var c = new GameObject("VisitDark").AddComponent<Canvas>();
                c.transform.SetParent(transform, false);
                c.renderMode = RenderMode.ScreenSpaceOverlay;
                c.sortingOrder = Order + 20;
                dark = new GameObject("Dark").AddComponent<Image>();
                dark.transform.SetParent(c.transform, false);
                var rt = dark.rectTransform;
                rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
                dark.raycastTarget = false;
                dark.color = Color.clear;
            }
            dark.enabled = true;
            for (float t = 0f; t < 0.35f; t += Time.unscaledDeltaTime)
            {
                float a = t / 0.35f;
                dark.color = new Color(0f, 0f, 0f, on ? a : 1f - a);
                yield return null;
            }
            dark.color = new Color(0f, 0f, 0f, on ? 1f : 0f);
            dark.enabled = on;
        }
    }
}
