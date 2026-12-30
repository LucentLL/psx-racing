using System;
using UnityEngine;

namespace PSXRacing.LifeSim
{
    /// <summary>One call, from the moment the hand goes to the phone until it is back on its cradle.</summary>
    public sealed class PhoneCall
    {
        /// <summary>Whose number: an id of the phone book (<see cref="Places"/>): "mechanic", "tow", "club:japanese", "event:rookie", "tonys".</summary>
        public string place = "";
        /// <summary>What it is about: <see cref="PhoneLine.AboutCar"/> and its sisters, or a word of your own (<see cref="PhoneTalk.Matter"/>). "": just a call.</summary>
        public string matter = "";
        /// <summary>Which car, event, ad, file: the matter's own id.</summary>
        public string id = "";
        /// <summary>They called the player.</summary>
        public bool theyRang;
        public PhoneStep step = PhoneStep.Over;
        /// <summary>What came of it, for whoever made the call: "" (nothing), or a word the talk leaves ("signed", "sold").</summary>
        public string result = "";
        internal Action<PhoneCall> after;
        public Place Place => Places.ById(place);
        public override string ToString() => (theyRang ? "from " : "to ") + place + (matter != "" ? " about " + matter + " " + id : "") + " [" + step + "]";
    }

    /// <summary>Where a call is. The player hears the bell (<see cref="Bell"/>) or the keys and the tone; then there is a voice.</summary>
    public enum PhoneStep { Over, Bell, PickUp, Dial, Tone, Talk, PutDown }

    /// <summary>Whatever can show a call over what is on the screen: the house's menu, the garage, a counter, the restaurant.</summary>
    public interface IPhoneHost
    {
        /// <summary>Why nobody can use the phone here just now ("a race is on"), or null.</summary>
        string PhoneRefusal();
        /// <summary>A call began (the player's own, or the bell rings): show it, over whatever is up.</summary>
        void PhoneOpen(PhoneCall call);
        /// <summary>It is over: take it away. The screen under it is the one that was there.</summary>
        void PhoneClose(PhoneCall call);
    }

    /// <summary>
    /// THE PHONE, FROM ANY SCREEN (owner, 2026-12-25: "the Phone tab should be removed and overlay the computer (or any other
    /// screen (maybe player is in garage or at Pizza restuarant talking on the phone, planning for events or making deals)").
    ///
    ///   PhoneLine.Ring(place, matter, id)       the player calls somebody about something
    ///   PhoneLine.RingHere(place, matter, id)   somebody calls the player
    ///   PhoneLine.HungUp                        a call is over (and <c>after</c>, for the one who made it)
    ///
    /// The caller knows nothing about pictures: the host of the scene (<see cref="IPhoneHost"/>) shows the call over the page
    /// that is up, and when it is over that page is still there. What is said is PhoneTalk's.
    /// </summary>
    public static class PhoneLine
    {
        /// <summary>
        /// LAB "phoneover" (PSX_PHONEOVER=0 / 1): a call stands over the page it is made from, with the handset in the hand, and the
        /// house has no PHONE page any more. ON since PC144. OFF: the PHONE page, as in PC143.
        /// </summary>
        public static bool On = Environment.GetEnvironmentVariable("PSX_PHONEOVER") != "0";

        // ---- what a call is about ----
        /// <summary>id = the car's id. The shops, the truck.</summary>
        public const string AboutCar = "car";
        /// <summary>id = the event's id. Its organizer; "" as the place finds him.</summary>
        public const string AboutEvent = "event";
        /// <summary>id = Viewings.KeyOf(listing). The seller of a car in the paper; "" as the place finds him.</summary>
        public const string AboutAd = "ad";
        /// <summary>id = the message's place in the machine. The shop's own calls (ShopTalk).</summary>
        public const string AboutMessage = "message";

        /// <summary>The call that is on, or the one that rings; null: the phone is on its cradle.</summary>
        public static PhoneCall Now { get; private set; }
        /// <summary>The handset is in the player's hand (on the desk only its cradle is left).</summary>
        public static bool InHand => Now != null && Now.step != PhoneStep.Bell && Now.step != PhoneStep.Over;
        /// <summary>
        /// The phone has the player's keys, pad and pointer: the page under it reads nothing while this is true (nor in the
        /// frame it ends in, so the B that hung up does not also close a window).
        /// </summary>
        public static bool Busy => Now != null || Time.frameCount == overFrame;
        static int overFrame = -1;
        /// <summary>It rings here, and nobody has picked it up.</summary>
        public static bool Ringing => Now != null && Now.step == PhoneStep.Bell;

        /// <summary>The bell began (true) or ended (false): whatever stands on the desk may light up and shake.</summary>
        public static event Action<bool> Bell;
        /// <summary>A call moved on: picked up, dialed, answered.</summary>
        public static event Action<PhoneCall> Step;
        /// <summary>A call is over: hung up, nobody picked up, or it led out of the house.</summary>
        public static event Action<PhoneCall> HungUp;

        static IPhoneHost host;
        /// <summary>Is there a phone where the player is?</summary>
        public static bool Here => Alive(host);
        static bool Alive(IPhoneHost h) => h != null && !(h is UnityEngine.Object o && o == null);

        /// <summary>The scene's menu says it can show calls, and that it is gone.</summary>
        public static void SetHost(IPhoneHost h)
        {
            if (ReferenceEquals(host, h)) return;
            if (Now != null) HangUp();
            host = h;
        }
        public static void ClearHost(IPhoneHost h) { if (ReferenceEquals(host, h)) SetHost(null); }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Fresh() { Now = null; host = null; overFrame = -1; Bell = null; Step = null; HungUp = null; }

        /// <summary>
        /// THE PLAYER CALLS. Null: he is dialing. Otherwise the reason, ready to be shown (he is on the phone already, there is
        /// none here, nobody has that number). <paramref name="after"/> runs once, when the phone is back on its cradle.
        /// </summary>
        public static string Ring(string place, string matter = "", string id = "", Action<PhoneCall> after = null) =>
            Begin(place, matter, id, false, after);

        /// <summary>
        /// SOMEBODY CALLS THE PLAYER: the bell rings where he is, and he picks up or lets it ring. Null: it rings. Otherwise
        /// the reason it does not; the caller leaves a message then, or tries again.
        /// </summary>
        public static string RingHere(string place, string matter = "", string id = "", Action<PhoneCall> after = null) =>
            Begin(place, matter, id, true, after);

        /// <summary>The player takes the phone in his hand with nobody in mind: whom to call is the first thing it asks (<see cref="PhoneCall.place"/> is "" until he has picked).</summary>
        public static string TakeOut(Action<PhoneCall> after = null) => Begin("", "", "", false, after);

        /// <summary>A call that was left on the line goes on (life151: he looked something up for them): nobody dials, nothing rings.</summary>
        public static string Back(string place, string matter = "", string id = "") => Begin(place, matter, id, false, null, PhoneStep.Talk);

        /// <summary>For the host: the number he picked from the book.</summary>
        public static void Pick(string place, string matter = "", string id = "")
        {
            if (Now == null) return;
            Now.place = place ?? ""; Now.matter = matter ?? ""; Now.id = id ?? "";
        }

        static string Begin(string place, string matter, string id, bool theyRang, Action<PhoneCall> after, PhoneStep first = PhoneStep.PickUp)
        {
            place = place ?? ""; matter = matter ?? ""; id = id ?? "";
            if (place == "" && matter != "") place = PhoneTalk.WhoFor(matter, id);
            if (!Here) return "There is no phone here.";
            if (Now != null) return theyRang ? "The line is busy." : "You are on the phone.";
            if (place == "" ? theyRang || matter != "" : Places.ById(place) == null) return "Nobody has that number.";
            string no = host.PhoneRefusal();
            if (no != null) return no;
            Now = new PhoneCall { place = place, matter = matter, id = id, theyRang = theyRang, after = after, step = theyRang ? PhoneStep.Bell : first };
            var call = Now;
            if (theyRang) Bell?.Invoke(true);
            Step?.Invoke(call);
            host.PhoneOpen(call);
            return null;
        }

        /// <summary>The player answers the bell (the phone on the desk is pressed, or the key for it).</summary>
        public static void Answer() { if (Ringing) To(PhoneStep.PickUp); }

        /// <summary>For the host: the call has come this far.</summary>
        public static void To(PhoneStep step)
        {
            if (Now == null || Now.step == step || step == PhoneStep.Over) return;
            bool rang = Now.step == PhoneStep.Bell;
            Now.step = step;
            if (rang) Bell?.Invoke(false);
            Step?.Invoke(Now);
        }

        /// <summary>The call is over, whoever ended it. The page under it stays; <c>after</c> and <see cref="HungUp"/> run last, with the phone free again.</summary>
        public static void HangUp()
        {
            var c = Now;
            if (c == null) return;
            bool rang = c.step == PhoneStep.Bell;
            c.step = PhoneStep.Over;
            Now = null;
            overFrame = Time.frameCount;
            if (rang) Bell?.Invoke(false);
            if (Here) host.PhoneClose(c);
            var after = c.after;
            c.after = null;
            after?.Invoke(c);
            HungUp?.Invoke(c);
        }
    }
}
