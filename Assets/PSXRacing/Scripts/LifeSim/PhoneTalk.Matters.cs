using System;
using System.Collections.Generic;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// WHAT A CALL IS ABOUT (PhoneLine.Ring's matter): who is called for it and where that talk begins. A matter without a row
    /// here is the place's own first line, as if the player had just dialed the number.
    ///
    /// A NEW ONE: a line in <see cref="BuildMatters"/>,
    ///     About("myword", id => "whose number", t => { ...; return "my.first.node"; });
    ///     N(new TalkNode { id = "my.first.node", line = t => "my.key", answers = new[] { ... } });
    /// and its words in Resources/PhoneTexts.txt. t.call.id is what the caller handed over; t.call.result is what he reads
    /// when the phone is down.
    /// </summary>
    public static partial class PhoneTalk
    {
        sealed class MatterRow
        {
            public Func<string, string> who;
            public Func<Talk, string> start;
        }
        static readonly Dictionary<string, MatterRow> matters = new Dictionary<string, MatterRow>();

        static void About(string matter, Func<string, string> who, Func<Talk, string> start = null) =>
            matters[matter] = new MatterRow { who = who, start = start };

        static void BuildMatters(Action<TalkNode> N)
        {
            matters.Clear();
            About(PhoneLine.AboutCar, id =>
            {
                var s = LifeSimManager.State;
                var at = CarWhere.StandPlace(s, s != null ? s.FindCar(id) : null);
                return at != null ? at.id : "mechanic";
            });
            BuildEvents(N);
            BuildOrders(N);
            BuildParts(N);
            BuildColor(N);
            About(PhoneLine.AboutAd, id => SellerId, t =>
            {
                var ad = t.s.newspaper != null ? t.s.newspaper.Find(l => l != null && Viewings.KeyOf(l) == t.call.id) : null;
                if (ad == null) return null;
                OpenAd(t, ad);
                return "seller.hello";
            });
        }

        static MatterRow MatterOf(string matter)
        {
            if (nodes == null) Build();
            return matter != null && matters.TryGetValue(matter, out var m) ? m : null;
        }

        /// <summary>Whose number a matter is for, when the caller did not say; "" for nobody.</summary>
        public static string WhoFor(string matter, string id)
        {
            var m = MatterOf(matter);
            return m != null && m.who != null ? m.who(id ?? "") ?? "" : "";
        }

        /// <summary>The voice at the other end of a call, or null: this number has no talk of its own (the truck, the cab).</summary>
        public static Talk Open(LifeState s, PhoneCall c)
        {
            var p = c != null ? Places.ById(c.place) : null;
            if (s == null || p == null) return null;
            var m = MatterOf(c.matter);
            if (m != null && m.start != null)
            {
                var t = new Talk { s = s, place = p, call = c, machine = !ShopTalk.AnswersNow(s, p) };
                string at = m.start(t);
                if (at != null) { t.Enter(at); return t; }
            }
            if (!Has(p)) return null;
            var own = Call(s, p, c.matter == PhoneLine.AboutCar ? s.FindCar(c.id) : null);
            own.call = c;
            return own;
        }
    }
}
