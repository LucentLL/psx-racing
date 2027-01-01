using System;

namespace PSXRacing.LifeSim
{
    /// <summary>The clothing shop's and the wheel shop's number (PlaceShops): what they have, when they are open, and the cab there. Nothing is sold on the phone.</summary>
    public static partial class PhoneTalk
    {
        static void BuildGoods(Action<TalkNode> N, string kind)
        {
            TalkAnswer Tell(string what, Func<Talk, bool> when = null) => new TalkAnswer { key = "goods." + what, live = true, when = when, go = t => { t.say = kind + "." + what; return t.node; } };
            N(new TalkNode
            {
                id = kind + ".hello", line = t => kind + ".hello", note = t => t.machine ? "note.goods.shut" : null,
                answers = new[]
                {
                    Tell("what"), Tell("hours"), Tell("kept", t => PlaceShops.Family(t.s, t.place.id)),
                    new TalkAnswer { key = "goods.cab", when = t => !t.machine && HomeCalls.TaxiRefusal(t.s) == null, under = t => MenuKit.Money(HomeCalls.TaxiReturnFare) + " FARE  ·  ONE BLOCK", go = t => { t.door = "cab"; return t.node; } },
                    new TalkAnswer { key = "never", go = t => null, spare = 1 },
                },
            });
        }
    }
}
