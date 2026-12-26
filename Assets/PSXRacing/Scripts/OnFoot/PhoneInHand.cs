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
            screen.phone = panel.phone = () => PhoneLine.On && !p.talking && p.Refusal() == null;
            panel.takePhone = p.menu.GroundTakeOut;
            return p;
        }

        /// <summary>A page of the scene's own is up that a call may stand over (the pizza shop's computer): he sits, nobody walks.</summary>
        static bool desk;
        public static void Desk(bool up) => desk = up;
        void OnDestroy() => desk = false;

        public string Refusal()
        {
            if (desk) return PauseMenu.IsOpen ? "Not now." : null;
            var s = LifeSimManager.State;
            if (s == null || s.cars == null || s.cars.Count == 0) return "There is no phone here yet.";
            // in the car, or at a counter, a wreck, a rival: another page has him
            return !ForecourtMode.OnFoot || PauseMenu.IsOpen || walk == null || !walk.isActiveAndEnabled ? "Not now." : null;
        }

        public bool Paused => PauseMenu.IsOpen;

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
