using UnityEngine;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// THE HOUSE'S MENU SHOWS CALLS (PhoneLine). This first step still turns to the phone's own page and comes back to the page
    /// the call was made from; the overlay takes its place without a change for anybody who calls PhoneLine.
    /// </summary>
    public partial class LifeHomeScreen : IPhoneHost
    {
        /// <summary>The page the call was made on; null: no call came through PhoneLine.</summary>
        string lineTab;
        /// <summary>The pop-up that is up is the bell.</summary>
        bool lineBell;

        string IPhoneHost.PhoneRefusal() =>
            ground != null ? ground.Refusal() :
            wizard || S == null || S.cars == null || S.cars.Count == 0 ? "There is no phone here yet."
            : popup != null || tab == "popup" || tab == "fate" ? "Not now." : null;

        void IPhoneHost.PhoneOpen(PhoneCall call)
        {
            if (OverOn) { OverOpen(call); return; }   // over the page: LifeHomeScreen.PhoneOver.cs
            lineTab = tab;
            if (!call.theyRang) { LineTalk(call); return; }
            popup = new HomePopup
            {
                title = PhoneTexts.Get(null, "ring.title", 0), text = PhoneTexts.Get(null, "ring.text", 0),
                yes = PhoneTexts.Get(null, "ring.yes", 0), no = PhoneTexts.Get(null, "ring.no", 0),
                onYes = () => { if (PhoneLine.Now == call) LineTalk(call); else Rebuild(); }, onNo = PhoneLine.HangUp,
            };
            lineBell = true;
            popupReturn = tab;
            tab = "popup";
            Rebuild();
        }

        void LineTalk(PhoneCall call)
        {
            lineBell = false;
            if (call.matter == PhoneLine.AboutEvent)   // (until the organizer has his talk: the sign-up as it is)
            {
                PhoneLine.HangUp();
                EventSignUp(Events.ById(call.id));
                return;
            }
            TalkDrop();
            towStep = 0; towDest = null; towDoneCar = "";
            phonePlace = call.place; phoneFrom = ""; phoneSaid = ""; phoneDoor = "";
            phoneOptPage = 0; phoneListPage = 0;
            if (PhoneTalkOn && call.place != "") talk = PhoneTalk.Open(S, call);
            if (call.matter == PhoneLine.AboutCar && S.FindCar(call.id) != null) { towCarId = call.id; towStep = 1; }
            PhoneLine.To(PhoneStep.Talk);
            tab = "phone";
            Rebuild();
        }

        void IPhoneHost.PhoneClose(PhoneCall call)
        {
            if (OverUp) { OverClose(call); return; }
            bool up = tab == "phone" || lineBell;
            if (up) { if (lineBell) popup = null; tab = lineTab ?? "main"; }
            lineTab = null; lineBell = false;
            TalkDrop();
            towStep = 0; towDest = null; phoneHoldShelf = HoldNotPicking;
            phonePlace = ""; phoneFrom = ""; phoneSaid = "";
            if (up && !lineGone) Rebuild();
        }

        /// <summary>Every frame: a call that led out of the house (the cab, a seller's street) is over.</summary>
        void PhoneLineTick()
        {
            if (OverOn) { OverRing(); return; }
            var c = PhoneLine.Now;
            if (c != null && lineBell && c.step == PhoneStep.PickUp) { ClosePopup(true); return; }   // (picked up on the desk)
            if (c == null || c.step != PhoneStep.Talk || tab == "phone" || tab == "popup") return;
            if (phoneDoor != "" && tab == phoneDoor && !HomeCalls.ByTaxi(S)) return;   // (the page an answer opened: BACK is the call again)
            PhoneLine.HangUp();
        }

        bool lineGone;
        void OnDestroy() { lineGone = true; PhotosAway(); PhoneSounds.Quiet(); PhoneLine.ClearHost(this); }
    }
}
