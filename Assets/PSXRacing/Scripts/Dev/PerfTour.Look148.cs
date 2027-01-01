using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using PSXRacing.LifeSim;

namespace PSXRacing
{
    /// <summary>
    /// WHAT PC148 SHOWS FOR THE FIRST TIME, IN THE BUILT GAME (BUILDER, 12-29). Pages, pressed by their own buttons (PerfTour.Desk.cs' way):
    ///
    /// home=ask      SLEEP on the morning of a race he is signed up for: the question, STAY UP, asked again, SLEEP ANYWAY
    /// home=body     a car with a bent body towed to the paint shop: the counter, the body work's list and prices, the order
    /// home=cards    the drag strip where a race is chosen: TRACK FILES, the city map, its page; the arcade's course list and its card. Nothing is pressed that
    ///               leaves for the strip: Charlotte is never loaded
    ///   (with PSX_TOUR_SAVE a copy of his save is what they are shown with)
    ///
    /// back:MPH:YAW:OFF   a word of still=, as wall: is, for the tail: the block stands behind the car, which goes into it backwards
    ///                    (OFF 3.85 = only the right rear corner meets it, -3.85 the left one; back:0 = only out on the drive)
    /// room:X:Y:Z:AX:AY:AZ   the garage at home: the camera at X,Y,Z of the room, looking at AX,AY,AZ (the places of LifePc148.ShotsRoom; eye:0 gives the view back)
    /// thing:NAME:RIGHT:UP:AHEAD   the same, looking at the middle of what is drawn under the garage's object NAME (EngineHoist), from there so many meters off
    /// flag:S             the race driven to the line by the car's driver, then S seconds: which cars of the race stand on the pavement past the line
    /// </summary>
    public partial class PerfTour
    {
        static bool Is148Place(string id) => id == "pages" || id == "inspect" || id == "ask" || id == "body" || id == "cards" || id == "garage153" || id == "shops153";
        IEnumerator Place148(string id) => id == "garage153" ? LookGarage153() : id == "shops153" ? LookShops153() : id == "pages" ? LookPages() : id == "inspect" ? LookInspect() : id == "ask" ? LookAsk() : id == "body" ? LookBodyShop() : LookStripCards();
        static bool HisSave => !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("PSX_TOUR_SAVE"));
        static string LookClock => LifeRules.DateLabel(S.day) + " " + LifeRules.SlotNames[S.slotIndex];

        /// <summary>Nothing in the calendar, no shop on the phone.</summary>
        static void LookFree()
        {
            S.playerJob = ""; S.clubs.Clear(); S.evEntries.Clear(); S.bookings.Clear(); S.dutyLog.Clear();
            Duty.lastNotice = null; ShopTalk.Ringing = null; SkipAsk.ForgetYes();
        }

        IEnumerator LookAsk()
        {
            LookFree(); S.day = Mathf.Max(3, S.day); S.racingRep = Mathf.Max(60f, S.racingRep); S.money = Mathf.Max(5000, S.money);
            var ev = Events.ById("rookie");
            var mine = S.cars.FirstOrDefault(c => Events.CarRefusal(ev, c) == null);
            if (mine == null)
            {
                var spec = CarCatalog.All.First(c => !c.IsRaceCar && !c.IsRallyCar && CarModelLibrary.LoadFor(c) != null && Events.CarRefusal(ev, new OwnedCar { specId = c.id, engine = 100f, paint = 100f }) == null);
                mine = CarMarket.MakeOwnedCar(S, spec, 92, 3000f, spec.price); if (!S.cars.Contains(mine)) S.cars.Add(mine);
            }
            S.activeCar = mine.id; mine.fuel = 95f;
            if (!Events.SignUp(S, ev, out string said, 0, true)) throw new DeskStop("no sign-up: " + said);
            S.day = Events.RaceDay(ev, S.evEntries[S.evEntries.Count - 1].edition, 0); S.slotIndex = LifeRules.MorningSlot;
            yield return DeskHome(); yield return DeskSecs(1f, 30);
            string at = LookClock; DeskShot("ask_1_home");
            DeskPress("Btn_SLEEP"); yield return DeskUntil(() => SkipPrompt.Up != null, 5f, "SLEEP asks first"); yield return DeskSecs(0.4f);
            DeskShot("ask_2_question"); DeskCheck(LookClock == at, "nothing has happened while it asks", LookClock);
            DeskPress("Btn_skip_no"); yield return DeskFrames(6); DeskCheck(SkipPrompt.Up == null && LookClock == at, "STAY UP: the clock where it was", LookClock);
            DeskPress("Btn_SLEEP"); yield return DeskUntil(() => SkipPrompt.Up != null, 5f, "SLEEP asks again"); yield return DeskFrames(4);
            DeskPress("Btn_skip_yes"); yield return DeskSecs(0.8f, 20); DeskCheck(SkipPrompt.Up == null && LookClock != at, "SLEEP ANYWAY: he slept", at + " to " + LookClock);
            DeskShot("ask_3_slept"); deskBad.RemoveAll(x => x.EndsWith("no camera to picture"));   // (these pages have no desk behind them)
        }

        IEnumerator LookBodyShop()
        {
            LookFree(); S.pendingParts.Clear(); if (S.phone != null) S.phone.cases.Clear(); S.money = Mathf.Max(20000, S.money);
            var car = S.ActiveCar; if (car == null || BodyShop.Known(S, car).Count == 0) car = S.cars.OrderByDescending(c => BodyShop.Known(S, c).Count).FirstOrDefault(c => BodyShop.Known(S, c).Count > 0);
            if (car == null) throw new DeskStop("no car with a bent body in this career (his save's copy, or DAMAGE first)");
            string no = "never asked"; for (int k = 0; k < 8 && no != null; k++) { if (k > 0) S.day++; S.slotIndex = LifeRules.MorningSlot; no = HomeCalls.Tow(S, car, "paint"); }
            if (no != null) throw new DeskStop("the truck does not take it to the paint shop: " + no);
            yield return DeskHome();
            HomeCalls.TaxiVisitOrd = Duty.NowOrd(S); HomeCalls.TaxiPlaceId = "paint";   // (a cab brought him to its counter)
            deskMenu.TourCar("paint", car.id); yield return DeskSecs(1f, 30); DeskShot("body_1_counter");
            DeskPress("Btn_BODY_WORK"); yield return DeskSecs(0.6f, 20); DeskShot("body_2_list");
            var jobs = ShopTalk.CaseOf(S, car); int total = jobs != null ? ShopTalk.Total(S, jobs, ShopTalk.Listed(jobs)) : 0;
            DeskCheck(jobs != null && total > 0, "an estimate", car.displayName + ", " + BodyShop.Known(S, car).Count + " things known, $" + total);
            DeskPress("Btn_ORDER_BODY"); yield return DeskSecs(0.5f, 12); if (SkipPrompt.Up != null) { DeskShot("body_3_question"); SkipPrompt.Up.Answer(true); yield return DeskSecs(0.5f, 12); }
            DeskShot("body_4_ordered"); DeskCheck(S.pendingParts.Any(p => p.carId == car.id), "ordered", string.Join(", ", S.pendingParts.Where(p => p.carId == car.id).Select(p => p.label)));
            deskBad.RemoveAll(x => x.EndsWith("no camera to picture"));
        }

        IEnumerator LookStripCards()
        {
            if (!HisSave) DeskSeed(); DeskSet.Boots = false; LifeHomeScreen.PcOnline = true;
            DeskCheck(DragVisit.InMenu, "the strip is on offer");
            yield return DeskHome(); yield return DeskSit(); deskMenu.TourStrip(); yield return DeskSecs(0.8f); DeskShot("cards_1_tracks");
            DeskCheck(StripSaid() > 0, "TRACK FILES names it", StripSaid() + " times");
            foreach (string b in new[] { "Btn_strip_line", "Btn_strip_tree", "Btn_strip_from_home" }) { var x = DeskFind(b); DeskCheck(x != null && x.IsInteractable(), b); }
            deskMenu.TourGo("computer", "map", ""); yield return DeskSecs(0.8f); DeskShot("cards_2_map"); DeskCheck(StripSaid() > 0, "the city map names it");
            deskMenu.TourGo("computer", "site", DragVisit.PlaceId); yield return DeskSecs(0.8f); DeskShot("cards_3_page");
            foreach (var p in new[] { ("courses:race", "cards_4_arcade_courses"), ("course:" + TrackCatalog.StripId + ":race", "cards_5_arcade_card") })
            {
                ArcadeMode.Simulate(true); ArcadeFrontEnd.PendingPage = p.Item1; RaceHandoff.ClearAll(); RaceHandoff.ClearResult(); deskMenu = null;
                SceneManager.LoadScene(0); yield return null; yield return null;
                yield return DeskUntil(() => FindFirstObjectByType<ArcadeFrontEnd>() != null, 60f, "the arcade"); yield return DeskSecs(0.8f, 30);
                DeskShot(p.Item2); DeskCheck(StripSaid() > 0, p.Item1 + " names it");
            }
            var go = DeskFind("Btn_start_tree"); DeskCheck(go != null && go.IsInteractable(), "the card's TO THE TREE");
            ArcadeMode.Simulate(false); deskBad.RemoveAll(x => x.EndsWith("no camera to picture"));
            yield return DeskHome();
        }

        IEnumerator StillBack(float mph, float yaw, float aside)
        {
            if (!wallHome) { wallHome = true; wallAt = car.transform.position; wallTurn = car.transform.rotation; }
            if (wallBlock != null) Destroy(wallBlock);
            var ai = car.GetComponent<AIDriver>(); if (ai != null) Destroy(ai);
            var ahead = wallTurn * Vector3.forward; ahead.y = 0f; ahead.Normalize(); Vector3 stand = wallAt + ahead * 16f;   // (at home the garage is right behind him: out on the drive first)
            if (Physics.Raycast(stand + Vector3.up * 3f, Vector3.down, out var floor, 12f, ~((1 << 2) | (1 << 10)), QueryTriggerInteraction.Ignore)) stand.y = floor.point.y + wallAt.y - LookGround(wallAt);
            car.TeleportTo(stand + Vector3.up * 0.05f, wallTurn);
            for (float t0 = Time.time; Time.time - t0 < 1.5f;) { car.throttleInput = 0f; car.brakeInput = 1f; car.steerInput = 0f; yield return null; }
            if (mph <= 0f) yield break;   // (back:0 - only out of the garage, room behind it for a picture of the whole car)
            var f = car.transform.forward; f.y = 0f; f.Normalize();
            Vector3 at = car.transform.position - f * 6.6f + Vector3.Cross(Vector3.up, f) * aside;
            if (Physics.Raycast(at + Vector3.up * 3f, Vector3.down, out var hit, 12f, ~((1 << 2) | (1 << 10)), QueryTriggerInteraction.Ignore)) at = hit.point;
            wallBlock = GameObject.CreatePrimitive(PrimitiveType.Cube); wallBlock.name = "BlockBehind";
            wallBlock.transform.SetPositionAndRotation(at + Vector3.up * 0.5f, Quaternion.LookRotation(Quaternion.Euler(0f, yaw, 0f) * f, Vector3.up)); wallBlock.transform.localScale = new Vector3(7f, 1f, 0.6f);
            foreach (var m in Resources.FindObjectsOfTypeAll<Material>()) if (m != null && m.name.ToLowerInvariant().Contains("concrete")) { wallBlock.GetComponent<MeshRenderer>().sharedMaterial = m; break; }
            var body = car.GetComponent<Rigidbody>(); var cr = car.GetComponent<CollisionResponder>(); var hits = cr != null ? cr.Hits : null; float v = mph * 0.44704f, met = -1f; var step = new WaitForFixedUpdate();
            for (float t0 = Time.time; Time.time - t0 < 1.2f;)
            {
                car.brakeInput = 0f; car.throttleInput = 0f; car.handbrakeInput = false; body.linearVelocity = -f * v; yield return step;
                float now = -Vector3.Dot(body.linearVelocity, f); if (now < v * 0.8f || (hits != null && hits.LostNow > 0.2f)) { met = now; break; }
            }
            float tick = Time.realtimeSinceStartup, longest = 0f;
            for (float t0 = Time.time; Time.time - t0 < 2.5f;) { car.throttleInput = 0f; car.brakeInput = 1f; yield return null; longest = Mathf.Max(longest, Time.realtimeSinceStartup - tick); tick = Time.realtimeSinceStartup; }
            string s = "BACKWARDS into the block, " + mph.ToString("0", SCI) + " mph, turned " + yaw.ToString("0", SCI) + ", " + aside.ToString("0.00", SCI) + " aside: " + (met < 0f ? "NEVER MET" : "met, " + met.ToString("0.0", SCI) + " m/s left after the step") + ", longest frame after it " + (longest * 1000f).ToString("0", SCI) + " ms";
            var led = cr != null ? cr.Damage : null; if (led != null) foreach (var i in led.incidents) s += "; zone " + i.zone + " side " + i.side + " corner " + i.corner + " dv " + i.dv.ToString("0.0", SCI) + " dents " + (i.dents == null ? 0 : i.dents.Count);
            StillSay(s);
            foreach (var mf in car.GetComponentsInChildren<MeshFilter>()) if (mf.GetComponent<CrashBody>() != null) StillSay("  body " + mf.name + ": " + CrashBody.Tell(mf));
        }

        void StillRoom(OffscreenView off, Vector3 eye, Vector3 at, string thing)
        {
            var world = FindFirstObjectByType<OnFoot.GarageWorld>(); if (world == null || world.crateAnchor == null) { StillSay("ROOM: no garage here"); return; }
            var room = Matrix4x4.TRS(world.crateAnchor.position, world.crateAnchor.rotation, Vector3.one) * Matrix4x4.TRS(new Vector3(-4.81f, 0.05f, -1.09f), Quaternion.Euler(0f, 180f, 0f), Vector3.one).inverse;   // (LifePc148.RoomIn)
            Vector3 from = room.MultiplyPoint3x4(eye), to = room.MultiplyPoint3x4(at);
            if (thing != null)
            {
                Renderer[] parts = null; float near = float.MaxValue;   // (the street's other houses have garages too: the one beside his car)
                foreach (var o in FindObjectsByType<Transform>()) if (o.name == thing)
                { var r = o.GetComponentsInChildren<Renderer>().Where(x => x.enabled).ToArray(); if (r.Length == 0) continue; float d = (r[0].bounds.center - car.transform.position).sqrMagnitude; if (d < near) { near = d; parts = r; } }
                if (parts == null) { StillSay("THING " + thing + ": nothing drawn by that name"); return; }
                var b = parts[0].bounds; foreach (var r in parts) b.Encapsulate(r.bounds); to = b.center; from = to + room.MultiplyVector(eye);
                StillSay("THING " + thing + ": " + parts.Length + " drawn parts, " + b.size.ToString("0.00", SCI) + " m, " + Mathf.Sqrt(near).ToString("0.0", SCI) + " m from the car; " + string.Join(", ", parts.Select(x => x.name).Distinct().Take(12)));
            }
            StillEye(off, false, 0f, 1f, 1f, 0f); var rig = stillEye.GetComponent<PopRig>(); rig.pos = from; rig.rot = Quaternion.LookRotation(to - from, Vector3.up);
        }

        IEnumerator StillFlag(float after)
        {
            var rm = RaceManager.Instance; var path = rm != null ? rm.path : null;
            if (path == null || !path.HasEnds || path.finishIndex <= 0) { StillSay("FLAG: not a race from a line to a line"); yield break; }
            float sp = path.spacing, fin = path.finishIndex * sp, r0 = Time.realtimeSinceStartup, g0 = Time.time; int Near(Vector3 p) => path.NearestIndex(p, -1, path.Count);
            while (Near(car.transform.position) < path.finishIndex && Time.realtimeSinceStartup - r0 < 900f) yield return null;
            StillSay("FLAG: line at " + fin.ToString("0", SCI) + " m, road ends at " + ((path.Count - 1) * sp).ToString("0", SCI) + " m; his car " + (Near(car.transform.position) < path.finishIndex ? "NEVER CAME" : "is over the line") + " after " + (Time.time - g0).ToString("0", SCI) + " s");
            var since = new Dictionary<CarController, float>(); var longest = new Dictionary<CarController, (float s, float at, float over)>();
            for (float t0 = Time.time; Time.time - t0 < after;)
            {
                foreach (var c in rm.allCars)
                {
                    if (c == null || !c.gameObject.activeInHierarchy) continue; int i = Near(c.transform.position); Vector3 t = path.GetTangent(i), d = c.transform.position - path.GetPoint(i); float lat = Vector3.Dot(d, Vector3.Cross(Vector3.up, t).normalized);
                    float over = path.HalfAt(i, lat) - (Mathf.Abs(lat) - 0.9f); bool stands = i * sp > fin && over > 0.05f && c.Body.linearVelocity.magnitude < 0.7f;
                    if (!stands) { since.Remove(c); continue; } if (!since.ContainsKey(c)) since[c] = Time.time; float s = Time.time - since[c]; if (!longest.TryGetValue(c, out var l) || s > l.s) longest[c] = (s, i * sp, over);
                }
                yield return new WaitForSeconds(0.25f);
            }
            var bad = longest.Where(k => k.Value.s > 5f).ToList();
            foreach (var k in bad) StillSay("  STANDS ON THE ROAD: " + k.Key.name + (k.Key == car ? " (his own car, left standing by the tour)" : "") + ", " + k.Value.s.ToString("0", SCI) + " s, " + (k.Value.at - fin).ToString("0", SCI) + " m past the line, " + k.Value.over.ToString("0.0", SCI) + " m of it over the road");
            foreach (var c in rm.allCars) if (c != null) { int i = Near(c.transform.position); StillSay("  " + c.name + ": " + (c.gameObject.activeInHierarchy ? (i * sp - fin).ToString("+0;-0", SCI) + " m from the line, " + (c.Body.linearVelocity.magnitude * 2.237f).ToString("0", SCI) + " mph" : "gone from the road")); }
            StillSay("FLAG " + after.ToString("0", SCI) + " s after his finish: " + (bad.Any(k => k.Key != car) ? "FAIL, rivals stand on the road" : "OK, no rival stands on the road"));
        }
    }
}

namespace PSXRacing.LifeSim
{
    public partial class LifeHomeScreen
    {
        /// <summary>A page that is about one car (the shops'), opened for the measuring run.</summary>
        internal void TourCar(string page, string carId) { garageCarId = carId; tab = page; TourLast = page + "/" + carId; Rebuild(); }
    }
}
