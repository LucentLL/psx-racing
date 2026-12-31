using UnityEngine;

namespace PSXRacing.LifeSim
{
    /// <summary>What a scene does for a call that is made on foot in it (OnFoot/PhoneInHand.cs).</summary>
    public interface IPhoneGround
    {
        /// <summary>Why he cannot take the phone out just now (he is in the car, another page is up), or null.</summary>
        string Refusal();
        /// <summary>The pause menu is up: the phone waits.</summary>
        bool Paused { get; }
        /// <summary>He is at his own house: an answer may lead to a page of the house.</summary>
        bool AtHome { get; }
        /// <summary>He stands and talks (true), or walks on (false).</summary>
        void Hands(bool onPhone);
        /// <summary>The desk he sits at with his phone on it, or null: on foot it is in his pocket.</summary>
        Devices.DeviceStage Desk { get; }
        /// <summary>A line of the scene's own.</summary>
        void Say(string line);
        /// <summary>Out of the scene, to a page of the house. What the drive cost is banked on the way.</summary>
        void Leave(string tab);
    }

    /// <summary>
    /// THE PHONE ON FOOT (owner, 2026-12-25: "maybe player is in garage or at Pizza restuarant talking on the phone, planning for
    /// events or making deals"). The talk is the house menu's, whole: this is that menu without a page, standing in a scene where
    /// he walks (<see cref="IPhoneGround"/>). It draws nothing but the call. An answer that needs a page of the house takes him
    /// there from his own house, and is refused anywhere else.
    /// </summary>
    public partial class LifeHomeScreen
    {
        /// <summary>The scene he walks in; null: this is the house's menu.</summary>
        IPhoneGround ground;
        bool groundPaused;
        /// <summary>The cars that stand at the house, as the call began.</summary>
        string groundCars;
        /// <summary>A line for the next scene, and the club whose page the next menu opens.</summary>
        static string groundCarry;
        static string PendingClub;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void GroundFresh() { groundCarry = null; PendingClub = null; PendingPartsCall = null; }

        /// <summary>The phone for a scene on foot. Goes with <paramref name="parent"/>.</summary>
        public static LifeHomeScreen OnGround(IPhoneGround g, Transform parent)
        {
            var go = new GameObject("PhoneOnFoot");
            go.transform.SetParent(parent, false);
            var m = go.AddComponent<LifeHomeScreen>();
            m.ground = g;
            m.screenWatch = new MenuKit.ScreenWatch();
            MenuKit.EnsureEventSystem();
            return m;
        }

        /// <summary>He is out, on foot or at a shop's counter: nothing leads to a page of the house from there.</summary>
        bool OverOut => ground != null ? !ground.AtHome : Town.TownReturn.Pending || HomeCalls.ByTaxi(S);

        /// <summary>For an answer that leads out of the talk. True: he has been told that it has to wait.</summary>
        bool OverOutSays()
        {
            if (!OverUp || !OverOut) return false;
            Toast("YOU ARE OUT: THAT HAS TO WAIT UNTIL YOU ARE HOME");
            return true;
        }

        void GroundTick()
        {
            TickToast();
            if (ground.Paused) { groundPaused = true; return; }
            if (groundPaused) { groundPaused = false; if (OverUp) OverDraw(); return; }   // (the key that closed the pause menu is not the talk's)
            if (!OverOn) { if (OverUp) PhoneLine.HangUp(); return; }
            PhoneLine.SetHost(this);
            if (screenWatch.Settled() && OverUp) { over.Place(); OverDraw(); }
            if (groundCarry != null && ground.Refusal() == null) { ground.Say(groundCarry); groundCarry = null; }
            if (OverTick()) return;
            OverRing();
            if (!OverUp && PhoneKey()) GroundTakeOut();
        }

        /// <summary>The key, the pad's button or the button on the glass.</summary>
        public void GroundTakeOut()
        {
            if (PhoneLine.Ringing) { PhoneLine.Answer(); return; }   // (it rings beside him: he takes it)
            if (ground == null || !OverOn || PhoneLine.Busy || ground.Refusal() != null) return;
            PhoneLine.TakeOut();
        }

        /// <summary>Rebuild, where there is no page: the words again, or out to the page an answer asked for.</summary>
        void GroundRebuild()
        {
            if (!OverUp || PhoneLine.Now == null) return;
            if (tab == lineTab) { OverDraw(); return; }
            string to = tab;
            if (to == "service" || to == "paint" || to == "dealer") PendingGarageCar = garageCarId;
            if (to == "club") PendingClub = clubView;
            if (to == "tune") { PendingGarageCar = garageCarId; PendingPartsCall = partsCall; }
            if (to == "paint" && colorCall != "") PendingColorCall = colorCall;
            if (to == "buy" && buyTarget != null) { PendingListing = buyTarget.specId; to = "market"; }
            PhoneLine.HangUp();
            ground.Leave(to);
        }

        void GroundOpen()
        {
            groundCars = GroundCars();
            ground.Hands(true);
        }

        /// <summary>The phone is away: he walks on. If the truck has been, the street is loaded again, so that what stands in it is so.</summary>
        void GroundClose(bool led, string say)
        {
            if (lineGone) return;   // (the street is being unloaded, he with it: the pause menu's way out, in the middle of a call)
            ground.Hands(false);
            if (led) return;
            if (groundCars != GroundCars())
            {
                groundCarry = say ?? "THE TRUCK HAS BEEN AND GONE";
                LifeSimManager.Save();
                ground.Leave("garagewalk");
                return;
            }
            if (say != null) ground.Say(say);
        }

        string GroundCars()
        {
            if (S == null) return "";
            var sb = new System.Text.StringBuilder(S.activeCar ?? "");
            foreach (var c in CarWhere.HomeOrder(S)) sb.Append('|').Append(c.id);
            return sb.ToString();
        }
    }
}
