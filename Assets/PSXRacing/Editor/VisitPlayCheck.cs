using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;
using PSXRacing.City;
using PSXRacing.LifeSim;
using PSXRacing.OnFoot;
using PSXRacing.Town;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// GO AND SEE A CAR IN CHARLOTTE (LAB "cityvisit"), PLAYED in the real city (PhoneFootPlayCheck.RunVisit): the advert with its
    /// address, GO AND SEE IT, the street from home and the map's line, the drive in by the pad, out, round the car, the seller's
    /// page, under the car, the test drive in the seller's car with his own left standing, the keys back, bought, home; and all
    /// eight places looked at on the way.
    ///   PSX_VISIT_SPOT = 1..8 (default 3)   PSX_VISIT_SLOT = block of the day (default 2)   PSX_VISIT_ALL = 0: only that one
    ///   PSX_VISIT_CASES = 1: what can go otherwise (no money, a full garage, the ad gone, saved and read again, left without
    ///   buying, home in the seller's car)   PSX_VISIT_PICTURES = 1: with pictures, for the card; 2: only until he has walked round it
    ///   -> PSXRacing_visit_play_check.txt, Screenshots/phone1225/visit_*.png
    /// </summary>
    public partial class PhoneFootCheckRunner
    {
        static int Env(string name, int or) => int.TryParse(Environment.GetEnvironmentVariable(name), out int v) ? v : or;
        static object Of(object o, string name) => o.GetType().GetField(name, Any).GetValue(o);
        static void Put(object o, string name, object v) => o.GetType().GetField(name, Any).SetValue(o, v);
        static Vector2 Flat(Vector3 p) => new Vector2(p.x, p.z);
        static string tag = "";
        const int PW = 2560, PH = 1440;

        /// <summary>The city as the player's window shows it, its streamed trees too (winter145's cure: no FindObjects finds their forest).</summary>
        static Color32[] City(Camera cam, int w, int h)
        {
            int w0 = CarDotsShots.W, h0 = CarDotsShots.H;
            CarDotsShots.W = w; CarDotsShots.H = h;
            CarDotsShots.BeforeRender = c => { LightLookShots.QueueForest(c); var ct = CityMeshTrees.Instance; if (ct != null && ct.Forest != null) ct.Forest.DrawNow(c, true); };
            var tex = CarDotsShots.Render(cam, FindAnyObjectByType<PSXCameraOutput>(), true);
            CarDotsShots.W = w0; CarDotsShots.H = h0; CarDotsShots.BeforeRender = null;
            var px = tex.GetPixels32();
            DestroyImmediate(tex);
            return px;
        }

        // (not the game's own small picture on its canvas, which would lie over the big one, and not the lines of figures at the edges)
        static Canvas[] Glass() => FindObjectsByType<Canvas>().Where(c => c.isRootCanvas && c.enabled && c.gameObject.activeInHierarchy && c.renderMode == RenderMode.ScreenSpaceOverlay && c.name != "DisplayCanvas" && c.GetComponentInParent<FpsOverlay>() == null &&
                                                                          c.GetComponent<CanvasScaler>() != null).OrderBy(c => c.sortingOrder).ToArray();

        /// <summary>The city from here, without the instruments.</summary>
        static void From(string name, Vector3 eye, Vector3 at, float fov = 55f)
        {
            if (blind) return;
            var cam = Camera.main;
            var pos = cam.transform.position; var rot = cam.transform.rotation; float f = cam.fieldOfView;
            if (Physics.Linecast(at + Vector3.up * 0.8f, eye, out var hit, ~(1 << 2), QueryTriggerInteraction.Ignore)) eye = hit.point + (at - eye).normalized * 0.4f;
            cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(at - eye)); cam.fieldOfView = fov;
            var px = worldPicture(cam, PW, PH);
            cam.transform.SetPositionAndRotation(pos, rot); cam.fieldOfView = f;
            var tex = new Texture2D(PW, PH, TextureFormat.RGB24, false);
            tex.SetPixels32(px); tex.Apply();
            File.WriteAllBytes(Path.Combine(PhoneFootPlayCheck.Shots, name + ".png"), tex.EncodeToPNG());
            Destroy(tex);
            PhoneFootPlayCheck.log.AppendLine("  picture " + name + ".png");
        }

        /// <summary>The lane that leads to the mouth of the drive, this far before it.</summary>
        static bool Lane(CityWorld world, Vector2 mouth, Vector2 house, float before, out Vector3 at, out Quaternion way)
        {
            at = default; way = Quaternion.identity;
            var map = world.Map;
            if (!map.NearestRoadPoint(mouth, 90f, true, out int ei, out float s, out _)) return false;
            var e = map.edges[ei];
            var t = e.TangentAt(s); var off = house - e.PointAt(s);
            bool along = e.oneway || t.x * off.y - t.y * off.x < 0f;
            float a = Mathf.Clamp(s + (along ? -before : before), 1f, e.length - 1f);
            var q = RoadSide.LanePoint(e, a, along);
            at = new Vector3(q.x, e.YAt(a) + 0.4f, q.y); way = RoadSide.Heading(e, a, along);
            return true;
        }

        IEnumerator Put(CarController car, Vector3 at, Quaternion way, float wait = 1.5f)
        {
            CityWorld.Active.EnsureRing(at, 1);
            Physics.SyncTransforms();
            if (Physics.Raycast(at + Vector3.up * 3f, Vector3.down, out var hit, 12f, (1 << 0) | (1 << CityWorld.RoadLayer), QueryTriggerInteraction.Ignore)) at.y = hit.point.y + 0.35f;
            car.TeleportTo(at, way);
            yield return new WaitForSeconds(wait);
        }

        static string Ahead(CarController car) => Physics.BoxCast(car.transform.position + Vector3.up * 0.6f, new Vector3(0.8f, 0.3f, 0.2f), car.transform.forward, out var hit, car.transform.rotation, 12f, ~0, QueryTriggerInteraction.Ignore) && hit.collider.transform.root != car.transform.root
            ? hit.collider.name + " at " + hit.distance.ToString("0.0") + " m" : "nothing";

        /// <summary>The ground round a place from above, a sign for every step: P paved, . lawn or bed, R roadway, # something stands there,
        /// o the car's point, ? nothing; the top is north.</summary>
        static string Plan(CityWorld world, Vector2 p, float half, float step)
        {
            CityVisit.FindPlace(world, new CitySpot { number = 1, car = p, mouth = p }, out _, out _, out _);   // (names the city's materials for Hard)
            var hard = typeof(CityVisit).GetMethod("Hard", BindingFlags.NonPublic | BindingFlags.Static);
            float y = (float)typeof(CityVisit).GetMethod("GuessY", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, new object[] { world, p });
            var sb = new System.Text.StringBuilder(); var names = new Dictionary<string, int>();
            int n = Mathf.RoundToInt(half / step);
            for (int j = n; j >= -n; j--)
            {
                sb.Append("        ");
                for (int i = -n; i <= n; i++)
                {
                    var q = new Vector3(p.x + i * step, y + 40f, p.y + j * step); char c = '?';
                    if (Physics.Raycast(q, Vector3.down, out var hit, 90f, (1 << 0) | (1 << CityWorld.RoadLayer), QueryTriggerInteraction.Ignore))
                    {
                        c = hit.collider.gameObject.layer == CityWorld.RoadLayer ? 'R' : (bool)hard.Invoke(null, new object[] { hit }) ? 'P' : '.';
                        string who = c + " " + hit.collider.name; names[who] = names.TryGetValue(who, out int k) ? k + 1 : 1;
                        if (Physics.CheckBox(hit.point + Vector3.up * 1f, new Vector3(0.3f, 0.6f, 0.3f), Quaternion.identity, (1 << 0) | (1 << CityWorld.SolidLayer), QueryTriggerInteraction.Ignore)) c = '#';
                    }
                    sb.Append(i == 0 && j == 0 ? 'o' : c);
                }
                sb.Append('\n');
            }
            return sb + "        " + string.Join(", ", names.OrderByDescending(k => k.Value).Take(8).Select(k => k.Key + " x" + k.Value)) + "\n";
        }

        float pulled;
        /// <summary>Three seconds of six tenths of the throttle: how far it comes, and what holds it back.</summary>
        /// <summary>The dice may give a car that is not offered for a drive (Viewings.TowOnly: one to four tired cars in a hundred): then without
        /// its worst fault, and the report says so.</summary>
        static void Drivable(Viewing v)
        {
            if (Viewings.TowOnly(v) == null) return;
            PhoneFootPlayCheck.log.AppendLine("  note " + v.car.displayName + " (" + string.Join(", ", v.car.faults.Select(f => f.id)) + "): no test drive, he says \"" + Viewings.TowOnly(v) + "\"; the check takes the worst fault out");
            v.car.faults.RemoveAll(f => f.id == "trans_slip" || f.id == FaultIds.UsedEngineWorn);
        }

        IEnumerator Pull(CarController car, OwnedCar who)
        {
            Vector3 from = car.transform.position, nose = car.transform.forward;
            var temp = car.GetComponent<EngineTemp>();
            PhoneFootPlayCheck.log.AppendLine("  note " + who.displayName + ", " + who.odoMiles.ToString("0") + " mi, faults " + (who.faults.Count == 0 ? "none" : string.Join(", ", who.faults.Select(f => f.id + " x" + FaultCatalog.Effect(f.id).accelMult.ToString("0.00")))) +
                "; pull x" + car.faultAccelMult.ToString("0.00") + ", heat x" + car.heatAccelMult.ToString("0.00") + ", " + (temp != null ? temp.celsius.ToString("0") + " C, " : "") + car.massKg.ToString("0") + " kg, uphill " + (Mathf.Asin(nose.y) * Mathf.Rad2Deg).ToString("0.0"));
            InputSystem.QueueStateEvent(pad, new GamepadState { rightTrigger = 1f });
            for (int i = 0; i < 6; i++)
            {
                yield return new WaitForSeconds(0.5f);
                PhoneFootPlayCheck.log.AppendLine("  note   " + car.speedKmh.ToString("0.0") + " km/h, gear " + car.currentGear + ", " + car.currentRPM.ToString("0") + " rpm, throttle " + car.throttleInput.ToString("0.00") + ", brake " + car.brakeInput.ToString("0.00") +
                                                  ", handbrake " + car.handbrakeInput + ", " + Vector3.Distance(from, car.transform.position).ToString("0.0") + " m, ahead of it " + Ahead(car));
            }
            pulled = Vector3.Dot(car.transform.position - from, nose);
            InputSystem.QueueStateEvent(pad, new GamepadState { leftTrigger = 1f });
            yield return new WaitForSeconds(2.5f);
            InputSystem.QueueStateEvent(pad, new GamepadState());
        }

        /// <summary>By the pad, as he would: along these points, to a stop at the last one.</summary>
        IEnumerator DriveTo(CarController car, List<Vector3> way, float limit, Action<bool, float> done)
        {
            int k = 0; float t0 = Time.time, closest = float.MaxValue;
            while (Time.time - t0 < limit)
            {
                Vector3 to = way[k] - car.transform.position; to.y = 0f;
                float d = to.magnitude; bool last = k == way.Count - 1;
                if (last) closest = Mathf.Min(closest, d);
                if (last && (d < 1.2f || d > closest + 0.6f)) break;
                if (!last && d < 4.5f) { k++; continue; }
                float a = Vector3.SignedAngle(Vector3.ProjectOnPlane(car.transform.forward, Vector3.up), to, Vector3.up), v = Mathf.Abs(car.speedKmh), want = last ? Mathf.Clamp(d * 2.2f, 4f, 11f) : 14f;
                var st = new GamepadState { leftStick = new Vector2(Mathf.Clamp(a / 28f, -1f, 1f), 0f), rightTrigger = v < want ? 0.35f : 0f, leftTrigger = v > want + 4f ? 0.4f : 0f };
                InputSystem.QueueStateEvent(pad, st);
                yield return null;
            }
            InputSystem.QueueStateEvent(pad, new GamepadState { leftTrigger = 1f });
            float t1 = Time.time;
            while (Mathf.Abs(car.speedKmh) > 0.6f && Time.time - t1 < 5f) yield return null;
            InputSystem.QueueStateEvent(pad, new GamepadState());
            yield return new WaitForSeconds(0.6f);
            Vector3 left = way[way.Count - 1] - car.transform.position; left.y = 0f;
            done(left.magnitude < 3.5f, left.magnitude);
        }

        IEnumerator AtTheSellers()
        {
            int no = Mathf.Clamp(Env("PSX_VISIT_SPOT", 3), 1, CitySpots.All.Length), slot = Env("PSX_VISIT_SLOT", 2);
            tag = "visit" + no + "_" + (slot >= 4 ? "evening_" : "day_");
            int pictures = Mathf.Max(Env("PSX_VISIT_PICTURES", 0), Env("PSX_VISIT_STILLS", 0));
            blind = pictures == 0 || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null;
            worldPicture = City;
            if (!blind) UnityEditor.ShaderUtil.allowAsyncCompilation = false;
            PhoneFootPlayCheck.log.AppendLine("  note block " + slot + " (" + LifeRules.SlotNames[slot] + "), " + (blind ? "no pictures" : "pictures") + ", " + SystemInfo.graphicsDeviceType + ", texture tier " + Environment.GetEnvironmentVariable("PSX_PROFILE"));
            // (without a card every frame complains of it: no stack under each line, or an hour's log is a gigabyte)
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                foreach (var kind in new[] { LogType.Log, LogType.Warning, LogType.Error, LogType.Assert }) Application.SetStackTraceLogType(kind, StackTraceLogType.None);
            // a fault in the check itself ends it, not the clock
            Application.logMessageReceived += (text, stack, kind) =>
            {
                if (kind != LogType.Exception || stopAt < 0f || stack == null || !stack.Contains(nameof(PhoneFootCheckRunner))) return;
                Check(false, "the check itself broke", text + " " + stack.Split('\n').FirstOrDefault(l => l.Contains(nameof(PhoneFootCheckRunner))));
                Done();
            };
            yield return Frames(40);
            Hands();
            yield return Frames(5);
            if (Env("PSX_VISIT_CASES", 0) == 1) { yield return SellersCases(); yield break; }
            if (Env("PSX_VISIT_PULL", 0) == 1) { yield return SellersPull(); yield break; }
            if (Env("PSX_VISIT_DRIVEN", 0) == 1) { yield return SellersDriven(); yield break; }
            if (Env("PSX_VISIT_TOUCH", 0) == 1) { yield return SellersTouch(); yield break; }
            if (Env("PSX_VISIT_STILLS", 0) == 1) { yield return SellersStills(); yield break; }
            // ---- at home: the paper ----
            menu = FindFirstObjectByType<LifeHomeScreen>();
            var ad = S.newspaper[0];
            var spot = CitySpots.Of(S, ad);
            Check(S.newspaper.Select(l => { CitySpots.Of(S, l); return l.citySpot; }).Distinct().Count() == Mathf.Min(8, S.newspaper.Count), "every car in the paper at a place of its own",
                  string.Join(", ", S.newspaper.Select(l => l.displayName + " $" + l.price + " -> " + CitySpots.At(l.citySpot).Address)));
            MenuKit.ScreenSizeOverride = new Vector2(1920, 1080);
            typeof(LifeHomeScreen).GetField("tab", Any).SetValue(menu, "market"); Call("Rebuild");
            yield return Frames(6);
            yield return Shot(tag + "1_paper", PW, PH, Get<Canvas>("canvas"));
            var row = Find("Btn_AD_0");
            Check(row != null, "the car is in the paper");
            if (row != null) row.GetComponent<Button>().onClick.Invoke();
            yield return Frames(6);
            string said = string.Join(" | ", Get<Canvas>("canvas").GetComponentsInChildren<Text>().Select(t => t.text));
            Check(said.Contains(spot.Address), "its advert says where", "SEE IT AT  " + spot.Address + "  ·  " + CitySpots.Seller(ad));
            yield return Shot(tag + "2_advert", PW, PH, Get<Canvas>("canvas"));
            foreach (var (w, h) in new[] { (1440, 1080), (2400, 1080) })
            {
                MenuKit.ScreenSizeOverride = new Vector2(w, h); Call("Rebuild");
                yield return Frames(5);
                yield return Shot(tag + "2_advert_" + w, w, h, Get<Canvas>("canvas"));
            }
            MenuKit.ScreenSizeOverride = Vector2.zero; Call("Rebuild");
            yield return Frames(5);
            var go = Find("Btn_SEE_IT");
            Check(go != null, "GO AND SEE IT");
            if (go == null) { Done(); yield break; }
            string ownId = S.activeCar; int day = S.day, slotWas = S.slotIndex, money = S.money, cars = S.cars.Count;
            go.GetComponent<Button>().onClick.Invoke();

            // ---- the city, the street from home ----
            yield return Until(() => CityMode.Instance != null && CityMode.Instance.Live && CityVisit.Here != null, 400f);
            var here = CityVisit.Here; var mode = CityMode.Instance;
            Check(here != null && mode != null && mode.Live, "Charlotte, on the errand", CityVisit.Title);
            if (here == null || mode == null) { Done(); yield break; }
            var car = mode.player; var world = mode.world; var fm = ForecourtMode.Instance;
            Check(Vector2.Distance(Flat(car.transform.position), CitySpots.Entry) < 60f, "he comes in on South Mint Street", Flat(car.transform.position));
            Check(S.slotIndex == slotWas && S.day == day, "nothing is spent yet");
            yield return new WaitForSeconds(4f);
            var mini = FindFirstObjectByType<HudMinimap>();
            float road = 0f;
            Check(CityVisit.Cue(out string cue, out _) && cue == spot.Address, "the line on the glass", cue);
            Check(mini != null && mini.GpsRemaining(out road), "the map leads there along the streets", (road / 1000f).ToString("0.0") + " km by road, " + (Vector2.Distance(Flat(car.transform.position), spot.car) / 1000f).ToString("0.0") + " km through the air");
            yield return Shot(tag + "3_from_home", PW, PH, Glass());

            // ---- every place, once ----
            if (Env("PSX_VISIT_ALL", 1) != 0)
                for (int i = 1; i <= CitySpots.All.Length; i++)
                {
                    var sp = CitySpots.At(i);
                    var old = Of(here, "sellerSpot") as Transform;
                    if (old != null) Destroy(old.gameObject);
                    Put(here, "sellerSpot", null); Put(here, "spot", sp);
                    var way0 = CityVisit.MouthOf(world, sp); Put(here, "mouth", way0);
                    bool lane = Lane(world, way0, sp.car, 16f, out var lp, out var lw);
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    world.EnsureRing(new Vector3(sp.car.x, 0f, sp.car.y), 1); Physics.SyncTransforms();
                    sw.Restart();
                    bool ok = CityVisit.FindPlace(world, sp, out var at, out var wayTo, out string how);
                    float ms = (float)sw.Elapsed.TotalMilliseconds;
                    yield return Put(car, lane ? lp : at + Vector3.up, lane ? lw : wayTo, 3f);
                    yield return new WaitForSeconds(1f);
                    var st = Of(here, "sellerSpot") as Transform;
                    Check(ok && st != null, i + "  " + sp.Address + ": it stands on the drive or the lot", how + ", " + ms.ToString("0.0") + " ms, " + Vector2.Distance(way0, Flat(at)).ToString("0") + " m from the way in, tilt " + Vector3.Angle(wayTo * Vector3.up, Vector3.up).ToString("0.0"));
                    if (sp.IsLot || !ok) PhoneFootPlayCheck.log.Append(Plan(world, sp.car, sp.IsLot ? 40f : 12f, sp.IsLot ? 1.6f : 0.6f));
                    if (st == null) continue;
                    Vector3 c = st.position + Vector3.up * 0.7f;
                    From("spot" + i + "_" + (slot >= 4 ? "evening" : "day") + "_street", car.transform.position + Vector3.up * 1.5f - car.transform.forward * 5.5f, c);
                    From("spot" + i + "_" + (slot >= 4 ? "evening" : "day") + "_near", c + st.forward * 7.5f + st.right * 3.5f + Vector3.up * 0.9f, c);
                    if (st.gameObject.activeSelf) From("spot" + i + "_" + (slot >= 4 ? "evening" : "day") + "_above", c - st.forward * 9f + st.right * 9f + Vector3.up * 16f, c);
                }
            {
                var old = Of(here, "sellerSpot") as Transform;
                if (old != null) Destroy(old.gameObject);
                Put(here, "sellerSpot", null); Put(here, "spot", spot); Put(here, "mouth", CityVisit.MouthOf(world, spot));
            }

            // ---- he drives up ----
            var mouthAt = CityVisit.MouthOf(world, spot);
            Check(Lane(world, mouthAt, spot.car, 26f, out var start, out var facing), "the street before the house");
            yield return Put(car, start, facing, 2.5f);
            var seller = Of(here, "sellerSpot") as Transform;
            Check(seller != null, "the car stands there before he does");
            if (seller == null) { Done(); yield break; }
            float farOff = Vector3.Distance(car.transform.position, seller.position);
            Check(!ForecourtMode.OfferGetOut && ((ForecourtMode.Prompt ?? "").StartsWith("NOT IN THE STREET") || farOff > 60f && !string.IsNullOrEmpty(CityVisit.Prompt)), "in the street no door opens, and he is told where", (ForecourtMode.Prompt ?? "-") + " | " + (CityVisit.Prompt ?? "-").Replace("\n", " / ") + " | " + farOff.ToString("0") + " m from the car");
            yield return Shot(tag + "4_arrival", PW, PH, Glass());
            // in front of its nose, off the street
            Vector3 stop = seller.position + seller.forward * 5.4f;
            Vector3 mouth = new Vector3(mouthAt.x, stop.y, mouthAt.y);
            var path = spot.IsLot ? null : new List<Vector3> { mouth + (mouth - stop).normalized * 0.5f, stop };
            bool drove = false; float missed = 0f;
            if (path != null) yield return DriveTo(car, path, 25f, (ok, m) => { drove = ok; missed = m; });
            PhoneFootPlayCheck.log.AppendLine("  note driven in by the pad from the lane: " + (path == null ? "not on a lot" : drove ? "yes, " + missed.ToString("0.0") + " m from the middle of the place" : "no, " + missed.ToString("0.0") + " m short; put there"));
            if (!drove || !ForecourtMode.OfferGetOut) yield return Put(car, stop + Vector3.up * 0.3f, seller.rotation * Quaternion.Euler(0f, 180f, 0f), 2f);
            Check(ForecourtMode.OfferGetOut, "parked off the street: he may get out", ForecourtMode.Prompt);
            yield return Shot(tag + "5_parked", PW, PH, Glass());
            Vector3 ownAt = car.transform.position; float ownFuel = car.GetComponent<FuelTank>().percent;
            yield return Press(GamepadButton.DpadLeft);
            if (!ForecourtMode.OnFoot) yield return Press(GamepadButton.West);
            yield return Until(() => ForecourtMode.OnFoot, 6f);
            Check(ForecourtMode.OnFoot, "out of the car, by the pad");
            if (!ForecourtMode.OnFoot) { Done(); yield break; }
            yield return Frames(10);
            var v = Viewings.ByKey(S, Viewings.KeyOf(ad));
            Check(CityVisit.PaidByTheDrive && v != null && v.visitDay == S.day && S.slotIndex == slotWas, "the visit is today's, the block not spent yet");

            if (Env("PSX_VISIT_ROUND", 0) == 1) yield return RoundIt(seller);
            // ---- round it ----
            foreach (var (name, side) in new[] { ("front", seller.forward * 4.6f + seller.right * 1.6f), ("side", seller.right * 3.6f), ("back", -seller.forward * 4.4f - seller.right * 1.4f), ("door", -seller.right * 2.4f + seller.forward * 0.4f) })
            {
                yield return Stand(seller.position + side, seller.position);
                yield return Shot(tag + "6_walk_" + name, PW, PH, Glass());
            }
            if (pictures == 2) { Done(); yield break; }
            var hand = FindFirstObjectByType<FootInteractor>();
            Check(hand != null && hand.Current != null && hand.Current.name == "SellerCar", "he is offered the seller", hand != null && hand.Current != null ? hand.Current.title + " / " + hand.Current.detail + " / " + hand.Current.action + " / " + hand.Current.action2 : "nothing");
            if (hand == null || hand.Current == null) { Done(); yield break; }

            // ---- a car of the traffic drives through him ----
            {
                var driven = new List<Transform>();
                CityTraffic.Instance?.DrivenCars(driven);
                var near = driven.Where(t => t != null && Vector3.Distance(t.position, Walk.transform.position) < 400f).OrderBy(t => Vector3.Distance(t.position, Walk.transform.position)).FirstOrDefault(t => t.GetComponent<Rigidbody>() != null && t.GetComponent<Rigidbody>().linearVelocity.magnitude > 5f);
                if (near == null) PhoneFootPlayCheck.log.AppendLine("  note no moving traffic near enough to walk in front of (" + driven.Count + " cars)");
                else
                {
                    var body = near.GetComponent<Rigidbody>();
                    var w = Walk; var cc = w.GetComponent<CharacterController>();
                    Vector3 back = w.transform.position; var turned = w.transform.rotation;
                    cc.enabled = false; w.transform.position = near.position + body.linearVelocity.normalized * 9f + Vector3.up * 0.2f; cc.enabled = true;
                    Vector3 stood = w.transform.position; float v0 = body.linearVelocity.magnitude, health = S.health, t0 = Time.time, min = float.MaxValue, tip = 0f;
                    while (Time.time - t0 < 2.5f && near != null) { min = Mathf.Min(min, Vector3.Distance(near.position, w.transform.position)); tip = Mathf.Max(tip, Vector3.Angle(near.up, Vector3.up)); yield return null; }
                    float moved = Vector2.Distance(Flat(stood), Flat(w.transform.position));
                    Check(moved < 0.3f && tip < 12f && S.health == health, "a car of the traffic does him no harm and is not thrown", "it came to " + min.ToString("0.0") + " m of him at " + (v0 * 3.6f).ToString("0") + " km/h, he moved " + moved.ToString("0.00") + " m, it tipped " + tip.ToString("0") + " degrees at most");
                    cc.enabled = false; w.transform.SetPositionAndRotation(back, turned); w.SnapYawToTransform(); cc.enabled = true;
                    yield return new WaitForSeconds(0.6f);
                }
            }

            // ---- the seller ----
            yield return Press(GamepadButton.South);
            yield return Frames(6);
            menu = Of(here, "page") as LifeHomeScreen;
            if (menu == null) { hand.Current?.onUse?.Invoke(); yield return Frames(6); menu = Of(here, "page") as LifeHomeScreen; Check(false, "A opens the seller's page (opened by hand)"); }
            else Check(true, "A: he talks to the seller");
            if (menu == null) { Done(); yield break; }
            Check(!Walk.enabled && Glass().All(c => c.sortingOrder >= CityVisit.Order), "he stands still, nothing of the street over the page", string.Join(", ", Glass().Select(c => c.name + " " + c.sortingOrder)));
            foreach (var (w, h) in new[] { (1920, 1080), (1440, 1080), (2400, 1080) })
            {
                MenuKit.ScreenSizeOverride = new Vector2(w, h); Call("Rebuild");
                yield return new WaitForSeconds(1f);
                yield return Shot(tag + "7_seller_" + w, w, h, Get<Canvas>("canvas"));
            }
            MenuKit.ScreenSizeOverride = Vector2.zero; Call("Rebuild");
            yield return Frames(4);
            int weather = RaceHandoff.WeatherOverride, cal = RaceHandoff.CalendarDay;
            Call("Rebuild");
            yield return Frames(3);
            Check(weather == RaceHandoff.WeatherOverride && cal == RaceHandoff.CalendarDay, "the page leaves the drive's weather alone");
            yield return Press(GamepadButton.East);
            yield return Frames(6);
            Check(Of(here, "page") as LifeHomeScreen == null && Walk != null && Walk.enabled && !PauseMenu.IsOpen, "B: he stands at the car again, nothing pauses");
            Check(!CityVisit.Driving && (bool)typeof(CityVisit).GetField("done", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null) == false, "and may talk again");

            // ---- under it ----
            hand.Current?.onUse2?.Invoke();
            yield return Frames(8);
            menu = Of(here, "page") as LifeHomeScreen;
            Check(menu != null && Get<string>("tab") == "inspect", "GET UNDER IT: the inspection");
            if (menu != null)
            {
                yield return new WaitForSeconds(1f);
                yield return Shot(tag + "8_under", PW, PH, Get<Canvas>("canvas"));
                yield return Press(GamepadButton.East);
                yield return Frames(6);
                Check(menu != null && Get<string>("tab") == "viewing", "B: back to the seller's page", menu != null ? Get<string>("tab") : "closed");
            }

            // ---- the test drive ----
            if (Of(here, "page") as LifeHomeScreen == null) { hand.Current?.onUse?.Invoke(); yield return Frames(6); }
            menu = Of(here, "page") as LifeHomeScreen;
            v.driveAsked = true; v.driveRefused = false; v.car.fuel = Mathf.Max(v.car.fuel, 40f);   // (one in five says no)
            Drivable(v);
            float sellerFuel = v.car.fuel; string sellerId = v.car.id;
            Call("Rebuild");
            yield return Frames(4);
            var keysOf = Find("Btn_VIEW_DRIVE");
            Check(keysOf != null, "TEST DRIVE IT");
            if (keysOf != null) keysOf.GetComponent<Button>().onClick.Invoke();
            yield return Until(() => CityVisit.Driving && !(bool)Of(here, "busy"), 20f);
            Check(CityVisit.Driving && RaceHandoff.TestDrive && RaceHandoff.CarId == sellerId && car.GetComponent<CarBody>().Def == CarShell.DefFor(CarCatalog.Get(v.car.specId)), "he sits in the seller's car", RaceHandoff.CarSpecId);
            var own = Of(here, "ownSpot") as Transform;
            Check(own != null && Vector2.Distance(Flat(own.position), Flat(ownAt)) < 1.5f && !seller.gameObject.activeSelf, "his own stands where he left it", own != null ? Vector2.Distance(Flat(own.position), Flat(ownAt)).ToString("0.00") + " m" : "gone");
            Check(Mathf.Abs(car.GetComponent<FuelTank>().percent - sellerFuel) < 1f, "with the seller's fuel", car.GetComponent<FuelTank>().percent);
            yield return Shot(tag + "9_test_drive", PW, PH, Glass());
            if (own != null) From(tag + "9_own_car_left", own.position + own.forward * -6f + own.right * 4f + Vector3.up * 1.6f, own.position + Vector3.up * 0.7f);
            Vector3 from = car.transform.position; float meters = mode.MetersDriven;
            PhoneFootPlayCheck.log.AppendLine("  note the test drive starts " + Vector3.Distance(from, seller.position).ToString("0.0") + " m from its place, " + Vector3.Distance(from, own != null ? own.position : from).ToString("0.0") + " m from his own car");
            var startWay = car.transform.rotation;
            yield return Pull(car, v.car);
            float ahead = pulled;
            Check(ahead > 5f && mode.MetersDriven > meters, "it drives, straight on, past his own car", ahead.ToString("0.0") + " m in 3 s");
            float testMeters = mode.MetersDriven - meters;
            yield return Put(car, from + Vector3.up * 0.2f, car.transform.rotation, 1.5f);
            Check(ForecourtMode.OfferGetOut && (ForecourtMode.Prompt ?? "").Contains("KEYS"), "back at the house: the keys", ForecourtMode.Prompt);
            yield return Press(GamepadButton.DpadLeft);
            if (CityVisit.Driving && !(bool)Of(here, "busy")) yield return Press(GamepadButton.West);
            yield return Until(() => !CityVisit.Driving && !(bool)Of(here, "busy"), 20f);
            menu = Of(here, "page") as LifeHomeScreen;
            Check(!RaceHandoff.TestDrive && RaceHandoff.CarId == ownId && Vector2.Distance(Flat(car.transform.position), Flat(ownAt)) < 1.5f, "his own car is under him again, where it stood", Vector2.Distance(Flat(car.transform.position), Flat(ownAt)).ToString("0.00") + " m");
            Check(Mathf.Abs(car.GetComponent<FuelTank>().percent - ownFuel) < 1.5f, "with its own fuel", ownFuel.ToString("0.0") + " -> " + car.GetComponent<FuelTank>().percent.ToString("0.0"));
            Check(car.GetComponent<CarBody>().Def == CarShell.DefFor(CarCatalog.Get(S.FindCar(ownId).specId)) && ForecourtMode.OnFoot && menu != null && v.testDrove, "and he stands before the seller", menu != null ? Get<string>("tab") : "no page");
            yield return new WaitForSeconds(0.8f);
            if (menu != null) yield return Shot(tag + "10_after_drive", PW, PH, Get<Canvas>("canvas"));

            // ---- bought ----
            var buy = Find("Btn_PAY_CASH");
            Check(buy != null, "BUY IT, cash");
            if (buy != null) buy.GetComponent<Button>().onClick.Invoke();
            yield return Frames(8);
            Check(S.cars.Count == cars + 1 && S.money < money && Of(here, "page") as LifeHomeScreen == null, "bought: it is in his garage, the page is gone", S.cars.Count + " cars, $" + money + " -> $" + S.money);
            yield return Stand(seller.position - seller.right * 2.4f, seller.position);
            Check(hand.Current == null || string.IsNullOrEmpty(hand.Current.action), "nothing more to sell him", hand.Current != null ? hand.Current.detail : "");
            yield return Shot(tag + "11_bought", PW, PH, Glass());

            // ---- home ----
            Call0(fm, "GetIn");
            yield return Until(() => !ForecourtMode.OnFoot, 8f);
            yield return new WaitForSeconds(1.2f);
            Check(!ForecourtMode.OnFoot, "back in his own car", CityVisit.Prompt);
            // the same start in his own car: is it the place, or the seller's car?
            yield return Put(car, from + Vector3.up * 0.2f, startWay, 1.5f);
            yield return Pull(car, S.FindCar(ownId));
            PhoneFootPlayCheck.log.AppendLine("  note his own car from the same place: " + pulled.ToString("0.0") + " m in 3 s");
            float total = mode.MetersDriven, tail = testMeters;
            var pause = FindFirstObjectByType<PauseMenu>();
            typeof(PauseMenu).GetMethod("ExitToMenu", Any).Invoke(pause, null);
            yield return Until(() => FindFirstObjectByType<LifeHomeScreen>() != null && CityMode.Instance == null, 200f);
            yield return Frames(30);
            Check(!CityVisit.Active && string.IsNullOrEmpty(S.activeViewing), "home: the visit is over");
            Check(Blocks == day * LifeRules.SlotCount + slotWas + 2, "two blocks of the day, as at the lot: the visit and the inspection", LifeRules.SlotNames[slotWas] + " -> " + LifeRules.SlotNames[S.slotIndex]);
            Check(S.cars.Count == cars + 1 && S.cars.Any(c => c.specId == ad.specId) && S.FindCar(ownId) != null, "both cars are his", string.Join(", ", S.cars.Select(c => c.displayName)));
            PhoneFootPlayCheck.log.AppendLine("  note " + total.ToString("0") + " m in the city, " + tail.ToString("0") + " m of them in the seller's car");
            Done();
        }

        // ------------------------------------------------------------------ what can go otherwise

        /// <summary>From the house, by the advert's own button, to the car's side: the city stands, he is out of his car.</summary>
        IEnumerator There(CarListing ad)
        {
            menu = FindFirstObjectByType<LifeHomeScreen>();
            typeof(LifeHomeScreen).GetField("tab", Any).SetValue(menu, "market"); Call("Rebuild");
            yield return Frames(5);
            var row = Find("Btn_AD_" + S.newspaper.IndexOf(ad));
            if (row != null) row.GetComponent<Button>().onClick.Invoke();
            yield return Frames(5);
            var go = Find("Btn_SEE_IT");
            if (go == null) { Check(false, "GO AND SEE IT", Get<string>("tab")); yield break; }
            go.GetComponent<Button>().onClick.Invoke();
            yield return Until(() => CityMode.Instance != null && CityMode.Instance.Live && CityVisit.Here != null, 400f);
            Check(CityVisit.Here != null, "Charlotte, on the errand", CityVisit.Title);
        }

        IEnumerator Out()
        {
            var here = CityVisit.Here; var mode = CityMode.Instance; var spot = (CitySpot)Of(here, "spot");
            CityWorld.Active.EnsureRing(new Vector3(spot.car.x, 0f, spot.car.y), 1); Physics.SyncTransforms();
            CityVisit.FindPlace(mode.world, spot, out var at, out var way, out _);
            yield return Put(mode.player, at + way * Vector3.forward * 5.4f + Vector3.up * 0.3f, way * Quaternion.Euler(0f, 180f, 0f), 2.5f);
            yield return Until(() => Of(here, "sellerSpot") as Transform != null && ForecourtMode.OfferGetOut, 10f);
            yield return Press(GamepadButton.West);
            yield return Until(() => ForecourtMode.OnFoot, 6f);
            Check(ForecourtMode.OnFoot, "parked, and out of the car");
            yield return Frames(10);
        }

        IEnumerator Home(string how)
        {
            typeof(PauseMenu).GetMethod("ExitToMenu", Any).Invoke(FindFirstObjectByType<PauseMenu>(), null);
            yield return Until(() => FindFirstObjectByType<LifeHomeScreen>() != null && CityMode.Instance == null, 200f);
            yield return Frames(30);
            menu = FindFirstObjectByType<LifeHomeScreen>();
            Check(!CityVisit.Active && string.IsNullOrEmpty(S.activeViewing), how + ": home, the visit is over", S.activeViewing);
            typeof(LifeHomeScreen).GetField("tab", Any).SetValue(menu, "market"); Call("Rebuild");
            yield return Frames(4);
            Check(Find("Btn_BACK_TO_SELLER") == null, "nobody buys it from his chair");
        }

        int Blocks => S.day * LifeRules.SlotCount + S.slotIndex;

        IEnumerator SellersCases()
        {
            menu = FindFirstObjectByType<LifeHomeScreen>();
            var see = typeof(LifeHomeScreen).GetMethod("SeeItInCharlotte", Any);
            string adKey = Viewings.KeyOf(S.newspaper[0]);
            CarListing Ad() => S.newspaper.FirstOrDefault(l => Viewings.KeyOf(l) == adKey);
            // ---- at home: no fuel, the row off, an ad that is gone: not to Charlotte ----
            float tank = S.ActiveCar.fuel; S.ActiveCar.fuel = 2f;
            Check(!(bool)see.Invoke(menu, new object[] { Ad() }) && !CityVisit.Active, "an empty tank: no drive to Charlotte is begun");
            S.ActiveCar.fuel = tank;
            CityVisit.On = false;
            Check(!(bool)see.Invoke(menu, new object[] { Ad() }) && !CityVisit.Active, "the LAB row off: the seller's own lot, as before");
            CityVisit.On = true;
            var stale = JsonUtility.FromJson<CarListing>(JsonUtility.ToJson(Ad()));
            Check(!(bool)see.Invoke(menu, new object[] { stale }) && !CityVisit.Active, "an ad that is not in the paper any more: no drive");

            // ---- the first evening: nothing comes of it ----
            string ownId = S.activeCar; int blocks = Blocks, cars = S.cars.Count; float miles = S.ActiveCar.odoMiles;
            S.money = 100;
            yield return There(Ad());
            if (CityVisit.Here == null) { Done(); yield break; }
            var here = CityVisit.Here; var ad = Ad(); int where = ad.citySpot;
            // the ad is gone by the time he is there
            S.newspaper.Remove(ad);
            yield return Out();
            var hook = Of(here, "sellerHook") as FootTarget;
            Check(hook != null && hook.onUse == null && string.IsNullOrEmpty(hook.action), "the ad is gone: nothing to talk about", hook != null ? hook.detail : "no car");
            S.newspaper.Insert(0, ad);
            typeof(CityVisit).GetMethod("Labels", Any).Invoke(here, null);
            Check(hook.onUse != null, "(the ad back in the paper) he talks", hook.action);
            // saved and read again, here
            LifeSimManager.Save();
            LifeSimManager.Reload();
            ad = Ad();
            Check(ad != null && ad.citySpot == where && Viewings.ByKey(S, adKey) != null && Viewings.ByKey(S, adKey).inCity, "saved and read again: the same place, the same visit", ad != null ? CitySpots.At(ad.citySpot).Address : "no ad");
            // no money
            hook.onUse();
            yield return Frames(6);
            menu = Of(here, "page") as LifeHomeScreen;
            Check(menu != null, "the seller's page after that");
            if (menu == null) { Done(); yield break; }
            string Words() => string.Join(" | ", Get<Canvas>("canvas").GetComponentsInChildren<Text>().Select(t => t.text));
            bool Dead(string name) { var b = Find(name); return b == null || b.GetComponent<Button>() == null || !b.GetComponent<Button>().interactable; }
            Check(Words().Contains("YOU HAVE $100") && Dead("Btn_PAY_CASH"), "no money: he is told what he has, and cannot buy");
            // a full garage
            S.money = 90000;
            var fill = new List<OwnedCar>();
            while (S.cars.Count < Room.GarageSlots(S)) { var c = JsonUtility.FromJson<OwnedCar>(JsonUtility.ToJson(S.FindCar(ownId))); c.id = "full" + fill.Count; fill.Add(c); S.cars.Add(c); }
            Call("Rebuild");
            yield return Frames(4);
            Check(Words().Contains("GARAGE IS FULL") && Dead("Btn_PAY_CASH"), "a full garage: he is told, and cannot buy", Room.GarageSlots(S) + " places");
            foreach (var c in fill) S.cars.Remove(c);
            Call("Rebuild");
            yield return Frames(4);
            Check(!Dead("Btn_PAY_CASH"), "with money and a place he could");
            // walks away
            Find("Btn_WALK_AWAY")?.GetComponent<Button>().onClick.Invoke();
            yield return Frames(5);
            Find("Btn_WALK_AWAY_YES")?.GetComponent<Button>().onClick.Invoke();
            yield return Frames(8);
            Check(Of(here, "page") as LifeHomeScreen == null && ForecourtMode.OnFoot && string.IsNullOrEmpty(S.activeViewing), "walked away: he stands in the street");
            Check(hook.onUse != null, "the seller is still there, should he think again", hook.action);
            yield return Frames(3);
            StartCoroutine((IEnumerator)typeof(ForecourtMode).GetMethod("GetIn", Any).Invoke(ForecourtMode.Instance, null));
            yield return Until(() => !ForecourtMode.OnFoot && CityVisit.Prompt != null, 8f);
            Check((CityVisit.Prompt ?? "").Contains("END DRIVE"), "in his car he is told how to go home", CityVisit.Prompt);
            yield return Home("without buying");
            Check(S.cars.Count == cars && S.money == 90000 && Ad() != null, "no car, no money gone, the ad still runs");
            Check(Blocks == blocks + 1, "one block of the day", Blocks - blocks);

            // ---- the next time: he drives off in it and ends the drive there ----
            var own = S.FindCar(ownId);
            while (S.slotIndex >= LifeRules.SlotCount - 1 || S.slotIndex < 1) { S.slotIndex = 2; }
            LifeSimManager.Save();
            blocks = Blocks; miles = own.odoMiles; float fuel = own.fuel;
            yield return There(Ad());
            if (CityVisit.Here == null) { Done(); yield break; }
            here = CityVisit.Here;
            var mode = CityMode.Instance; var car = mode.player;
            yield return new WaitForSeconds(2f);
            yield return Out();
            float ownFuel = car.GetComponent<FuelTank>().percent, ownDrove = mode.MetersDriven;
            var v = Viewings.ByKey(S, adKey);
            v.driveAsked = true; v.driveRefused = false; v.testDrove = false; v.car.fuel = 60f;
            string sellerId = v.car.id;
            ((ISpotHost)here).TestDrive(v);
            yield return Until(() => CityVisit.Driving && !(bool)Of(here, "busy"), 20f);
            Check(CityVisit.Driving && RaceHandoff.CarId == sellerId, "he sits in the seller's car");
            // a knock in the seller's car
            var resp = car.GetComponent<CollisionResponder>();
            float score = ((CollisionResponder.LegRecord)Of(here, "ownLeg")).score;
            typeof(CollisionResponder).GetProperty("DamageScore").SetValue(resp, score + 50f);
            InputSystem.QueueStateEvent(pad, new GamepadState { rightTrigger = 0.8f });
            yield return new WaitForSeconds(6f);
            InputSystem.QueueStateEvent(pad, new GamepadState());
            float all = mode.MetersDriven, tested = all - ownDrove;
            Check(tested > 20f, "and drives off with it", tested.ToString("0") + " m");
            // too long: the seller calls
            Put(here, "outSince", Time.time - 400f);
            yield return Frames(4);
            Check((CityVisit.Prompt ?? "").Contains("PAGER"), "too long: the seller wants it back", CityVisit.Prompt);
            float stamped = -1f, banked = -1f; string carOf = null;
            void Seen(UnityEngine.SceneManagement.Scene a, UnityEngine.SceneManagement.LoadSceneMode b) { stamped = RaceHandoff.MetersDriven; banked = RaceHandoff.DamageScore; carOf = RaceHandoff.CarId; }
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += Seen;
            yield return Home("ended in the seller's car");
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= Seen;
            own = S.FindCar(ownId); v = Viewings.ByKey(S, adKey);
            Check(carOf == ownId && Mathf.Abs(stamped - ownDrove) < 30f, "the drive that counts is his own car's, without the seller's meters", stamped.ToString("0") + " m of " + all.ToString("0") + " m");
            Check(Mathf.Abs(banked - score) < 0.5f, "the knock in the seller's car is not his car's", banked.ToString("0.0"));
            Check(own != null && Mathf.Abs(own.fuel - ownFuel) < 2f && own.odoMiles - miles < 1f + ownDrove / 1609f, "his fuel and his miles are his own", ownFuel.ToString("0.0") + " -> " + own.fuel.ToString("0.0") + " %, " + (own.odoMiles - miles).ToString("0.00") + " mi");
            Check(!RaceHandoff.TestDrive && v != null && v.testDrove && S.FindCar(sellerId) == null && S.activeCar == ownId, "the seller has his car back, the drive is on the visit");
            Check(Blocks == blocks + 1, "one block of the day", Blocks - blocks);
            Done();
        }

        void Call0(object o, string coroutine) => ((MonoBehaviour)o).StartCoroutine((IEnumerator)o.GetType().GetMethod(coroutine, Any).Invoke(o, null));
    }
}
