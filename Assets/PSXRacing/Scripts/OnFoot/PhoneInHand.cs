using UnityEngine;
using PSXRacing.LifeSim;

namespace PSXRacing.OnFoot
{
    /// <summary>
    /// THE PHONE IN HIS POCKET, for the player on foot in the town and at his own house (LAB "phoneover"): P, the pad's VIEW or the
    /// button on the glass takes it out, and it rings here when a shop calls back. While he talks he stands still: the walker,
    /// the USE key and the prompts are off, the street goes on. The call itself is LifeHomeScreen.PhoneGround.cs.
    /// </summary>
    public sealed class PhoneInHand : MonoBehaviour, IPhoneGround
    {
        FirstPersonWalk walk;
        FootInteractor interactor;
        FootScreen screen;
        CarController car;
        LifeHomeScreen menu;
        bool talking, looked, sat;

        public static PhoneInHand Give(GameObject on, FirstPersonWalk walk, FootInteractor interactor, FootScreen screen, FootTouchPanel panel, CarController car)
        {
            var p = on.AddComponent<PhoneInHand>();
            p.walk = walk; p.interactor = interactor; p.screen = screen; p.car = car;
            p.menu = LifeHomeScreen.OnGround(p, on.transform);
            his = p;
            screen.phone = panel.phone = () => PhoneLine.On && !p.talking && p.Refusal() == null;
            panel.takePhone = p.menu.GroundTakeOut;
            return p;
        }

        /// <summary>A page of the scene's own is up that a call may stand over (the pizza shop's computer): he sits, nobody walks.</summary>
        static bool desk;
        public static void Desk(bool up) => desk = up;
        static PhoneInHand his;
        /// <summary>The phone that lies beside the shop's machine was picked: out with it, or answered.</summary>
        public static void Pick() { if (his != null) his.menu.GroundTakeOut(); }
        void OnDestroy() => desk = false;

        // =================== Tony's line ===================

        const float FirstRing = 5f, NextRing = 7f;
        /// <summary>After the first order of a shift this many of ten are called in; the rest stand on the counter without a call.</summary>
        const int CalledIn = 6;
        Town.TownWorld town;
        PizzaRun.Order heard;
        bool willRing;
        float ringAt;

        /// <summary>At the shop, on a shift, with nothing on the seat: the next order is called in, on the phone he has on him.</summary>
        void Update()
        {
            if (!PhoneLine.On || PizzaRun.Carrying || PhoneLine.Busy || !desk && screen.place != Town.TownVenue.TitleOf(Town.TownVenue.Kind.Pizzeria)) { ringAt = 0f; return; }
            if (ringAt <= 0f) { ringAt = Time.unscaledTime + (PizzaRun.Orders.Count <= 1 ? FirstRing : NextRing); return; }
            if (Time.unscaledTime < ringAt || Refusal() != null) return;
            ringAt = Time.unscaledTime + 2f;
            if (town == null) town = FindFirstObjectByType<Town.TownWorld>();
            var up = town != null && town.TakeRefusal() == null ? town.NextOrder() : null;
            if (up == null || up.house < 0) return;
            if (up != heard) { heard = up; willRing = up.number == 1 || Random.Range(0, 10) < CalledIn; }
            if (!willRing || PhoneLine.RingHere(PhoneTalk.BossId, PhoneTalk.AboutOrder, up.number.ToString(), OrderCalled) != null) return;
            willRing = false;
        }

        void OrderCalled(PhoneCall c)
        {
            if (this == null || c.result == "taken" || desk) return;   // (the shop's computer shows the ticket)
            screen.Toast("TONY HAS IT. THE TICKET IS UP AT THE COUNTER.");
        }

        public string Refusal()
        {
            if (desk) return PauseMenu.IsOpen ? "Not now." : null;
            var s = LifeSimManager.State;
            if (s == null || s.cars == null || s.cars.Count == 0) return "There is no phone here yet.";
            // in the car, or at a counter, a wreck, a rival: another page has him
            return !ForecourtMode.OnFoot || PauseMenu.IsOpen || walk == null || !walk.isActiveAndEnabled ? "Not now." : null;
        }

        public bool Paused => PauseMenu.IsOpen;

        Devices.DeviceStage IPhoneGround.Desk => desk && Town.ShopScreen.Up != null ? Town.ShopScreen.Up.Stage : null;

        public bool AtHome => screen != null && screen.place == Town.TownLayout.StreetName;

        public void Hands(bool onPhone)
        {
            if (onPhone == talking) return;
            talking = onPhone;
            if (onPhone) sat = desk;
            if (sat) return;   // (the page has him already)
            if (onPhone) looked = walk.MouseCaptured;
            interactor.enabled = !onPhone;
            screen.show = !onPhone;
            walk.enabled = !onPhone;   // (frees the pointer)
            if (!onPhone && looked) walk.TakePointer();
        }

        public void Say(string line) => screen.Toast(line);

        public void Leave(string tab)
        {
            // walking round your own house is no drive (GarageWorld.Leave)
            var cm = City.CityMode.Instance;
            Town.TownExit.GoHome(car, tab, commute: cm == null || cm.MetersDriven < 60f);
        }
    }
}
