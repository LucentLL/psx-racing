using System;
using System.Collections;
using System.Linq;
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
    /// PSX_VISIT_STILLS=1 (the card is needed): the eight stills for the owner, from where he stands or sits, 2560 x 1440. By day at a house:
    /// the house, the car from the front, the talk, under the car, the test drive, the garage with the new car, and the store lot on the
    /// way; in the evening (PSX_VISIT_SPOT=8) the apartments' lot alone.
    /// </summary>
    public partial class PhoneFootCheckRunner
    {
        /// <summary>The seller, his car and the way in at another place of the eight.</summary>
        IEnumerator Move(CityVisit here, CitySpot to)
        {
            var world = CityMode.Instance.world;
            var old = Of(here, "sellerSpot") as Transform;
            if (old != null) Destroy(old.gameObject);
            Put(here, "sellerSpot", null); Put(here, "spot", to); Put(here, "mouth", CityVisit.MouthOf(world, to));
            world.EnsureRing(new Vector3(to.car.x, 0f, to.car.y), 2); Physics.SyncTransforms();
            yield return null;
        }

        /// <summary>He drives up, parks before its nose and gets out.</summary>
        IEnumerator ParkAndOut(CityVisit here, CitySpot spot)
        {
            var car = CityMode.Instance.player; var world = CityMode.Instance.world;
            Lane(world, CityVisit.MouthOf(world, spot), spot.car, 26f, out var start, out var facing);
            yield return Put(car, start, facing, 6f);   // (the tiles round it stand up at a drive's pace)
            var seller = Of(here, "sellerSpot") as Transform;
            if (seller == null) { Check(false, "the car stands there"); yield break; }
            yield return Put(car, seller.position + seller.forward * 5.6f + Vector3.up * 0.3f, seller.rotation * Quaternion.Euler(0f, 180f, 0f), 2.5f);
            // (stopped as he would, on the brake: a car set down on the slope of a drive rolls back into the street)
            for (float t = 0f; t < 2f && car.speedKmh > 0.8f; t += Time.deltaTime) { InputSystem.QueueStateEvent(pad, new GamepadState { leftTrigger = 0.7f }); yield return null; }   // (off it as it stands: held on, the box takes reverse)
            InputSystem.QueueStateEvent(pad, new GamepadState()); yield return Until(() => ForecourtMode.OfferGetOut, 4f);
            string door = (ForecourtMode.OfferGetOut ? "offered, " : "not offered, ") + ForecourtMode.Prompt;
            yield return Press(GamepadButton.West);
            yield return Until(() => ForecourtMode.OnFoot, 6f);
            Check(ForecourtMode.OnFoot, "out of the car at " + spot.Address, "before: " + door + "; now " + (ForecourtMode.OfferGetOut ? "offered, " : "not offered, ") + ForecourtMode.Prompt + ", " + Vector3.Distance(car.transform.position, seller.position).ToString("0.0") + " m from the seller's car, " + car.speedKmh.ToString("0.0") + " km/h, up " + car.transform.up.y.ToString("0.00") + ", " + Of(ForecourtMode.Instance, "phase") + ", input " + car.GetComponent<PlayerCarInput>().inputEnabled);
            if (!ForecourtMode.OnFoot) yield break;
            yield return new WaitForSeconds(3f);
        }

        /// <summary>Where a man on foot can stand to see the car and what it stands before: the first of these that is not in a wall or a hedge.</summary>
        IEnumerator Before(Transform seller, float ahead, float aside)
        {
            foreach (float side in new[] { aside, -aside, aside * 0.5f, -aside * 0.5f })
            {
                Vector3 p = seller.position + seller.forward * ahead + seller.right * side;
                if (!Physics.Raycast(p + Vector3.up * 4f, Vector3.down, out var hit, 9f, (1 << 0) | (1 << CityWorld.RoadLayer), QueryTriggerInteraction.Ignore)) continue;
                Vector3 eye = hit.point + Vector3.up * 1.65f;
                if (Physics.CheckSphere(eye, 0.5f, ~(1 << 2), QueryTriggerInteraction.Ignore) || Physics.Linecast(eye, seller.position + Vector3.up * 1.7f, ~(1 << 2), QueryTriggerInteraction.Ignore)) continue;
                yield return Stand(hit.point, seller.position + Vector3.up * 0.4f);
                yield break;
            }
            yield return Stand(seller.position + seller.forward * ahead * 0.6f, seller.position + Vector3.up * 0.4f);
        }

        IEnumerator SellersStills()
        {
            var ad = S.newspaper[0]; var spot = CitySpots.Of(S, ad); bool evening = Env("PSX_VISIT_SLOT", 2) >= 4;
            yield return There(ad);
            if (CityVisit.Here == null) { Done(); yield break; }
            var here = CityVisit.Here; var car = CityMode.Instance.player;
            yield return new WaitForSeconds(3f);
            if (evening)
            {
                yield return ParkAndOut(here, spot);
                var it = Of(here, "sellerSpot") as Transform;
                if (it == null) { Done(); yield break; }
                yield return Before(it, 8.5f, 3f);
                yield return Shot("still7_" + spot.Address.Replace(' ', '_').Replace(",", "").ToLowerInvariant() + "_evening", PW, PH, Glass());
                Done(); yield break;
            }
            // the store's lot first, he is driving past
            var lot = CitySpots.All.First(p => p.IsLot);
            yield return Move(here, lot);
            yield return ParkAndOut(here, lot);
            var stall = Of(here, "sellerSpot") as Transform;
            if (stall != null) { yield return Before(stall, 8.5f, 3f); yield return Shot("still6_store_lot_day", PW, PH, Glass()); }
            Call0(ForecourtMode.Instance, "GetIn");
            yield return Until(() => !ForecourtMode.OnFoot, 8f);
            yield return new WaitForSeconds(1f);
            yield return Move(here, spot);
            yield return ParkAndOut(here, spot);
            var seller = Of(here, "sellerSpot") as Transform;
            if (seller == null || !ForecourtMode.OnFoot) { Done(); yield break; }
            yield return Before(seller, 14f, 5f);
            yield return Shot("still1_house", PW, PH, Glass());
            yield return Stand(seller.position + seller.forward * 4.4f - seller.right * 1.5f, seller.position + Vector3.up * 0.3f);
            yield return Shot("still2_car_front", PW, PH, Glass());
            yield return Stand(seller.position - seller.right * 2.4f + seller.forward * 0.4f, seller.position);
            var hand = FindFirstObjectByType<FootInteractor>();
            hand.Current?.onUse?.Invoke();
            yield return Frames(8);
            menu = Of(here, "page") as LifeHomeScreen;
            if (menu == null) { Check(false, "the talk"); Done(); yield break; }
            var v = Viewings.ByKey(S, Viewings.KeyOf(ad)); v.driveAsked = true; v.driveRefused = false; v.car.fuel = Mathf.Max(40f, v.car.fuel);
            Drivable(v);
            MenuKit.ScreenSizeOverride = new Vector2(PW, PH); Call("Rebuild"); yield return new WaitForSeconds(1.5f);
            yield return Shot("still3_the_talk", PW, PH, Get<Canvas>("canvas"));
            Find("Btn_VIEW_UNDER")?.GetComponent<Button>().onClick.Invoke();
            yield return new WaitForSeconds(1.5f);
            Check(Get<string>("tab") == "inspect", "under the car", Get<string>("tab"));
            yield return Shot("still4_under_the_car", PW, PH, Get<Canvas>("canvas"));
            typeof(LifeHomeScreen).GetField("tab", Any).SetValue(menu, "viewing"); Call("Rebuild"); yield return Frames(5);
            MenuKit.ScreenSizeOverride = Vector2.zero;
            Find("Btn_VIEW_DRIVE")?.GetComponent<Button>().onClick.Invoke();
            yield return Until(() => CityVisit.Driving && !(bool)Of(here, "busy"), 20f);
            Check(CityVisit.Driving, "the test drive");
            if (!CityVisit.Driving) { Done(); yield break; }
            InputSystem.QueueStateEvent(pad, new GamepadState { rightTrigger = 0.6f });
            yield return new WaitForSeconds(3f);
            yield return Shot("still5_test_drive", PW, PH, Glass().Concat(FindObjectsByType<Canvas>().Where(c => c.isRootCanvas && c.name == "HUDCanvas" && c.enabled)).ToArray());
            for (float t = 0f; t < 5f && car.speedKmh > 0.8f; t += Time.deltaTime) { InputSystem.QueueStateEvent(pad, new GamepadState { leftTrigger = 0.8f }); yield return null; }
            InputSystem.QueueStateEvent(pad, new GamepadState());
            yield return new WaitForSeconds(0.8f);
            typeof(CityVisit).GetMethod("EndDrive", Any).Invoke(here, new object[] { null });
            yield return Until(() => !CityVisit.Driving && !(bool)Of(here, "busy"), 20f);
            menu = Of(here, "page") as LifeHomeScreen;
            Find("Btn_PAY_CASH")?.GetComponent<Button>().onClick.Invoke();
            yield return Frames(10);
            Check(S.cars.Count == 2, "bought", S.cars.Count + " cars");
            var bought = S.cars.FirstOrDefault(c => c.specId == ad.specId);
            Call0(ForecourtMode.Instance, "GetIn");
            yield return Until(() => !ForecourtMode.OnFoot, 8f);
            yield return Home("the stills");
            menu = FindFirstObjectByType<LifeHomeScreen>();
            if (menu != null && bought != null)
            {
                MenuKit.ScreenSizeOverride = new Vector2(PW, PH);
                typeof(LifeHomeScreen).GetField("garageCarId", Any)?.SetValue(menu, bought.id);
                typeof(LifeHomeScreen).GetField("tab", Any).SetValue(menu, "garage"); Call("Rebuild");
                yield return new WaitForSeconds(2f);
                yield return Shot("still8_garage_new_car", PW, PH, Get<Canvas>("canvas"));
                MenuKit.ScreenSizeOverride = Vector2.zero;
            }
            Done();
        }
    }
}
