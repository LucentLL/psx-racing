using System;
using System.Collections.Generic;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// AN ORDER ON TONY'S LINE (owner, 2026-12-25: "when player "goes to work" then select their car from home, but start work at
    /// computer or answering phone"). Whoever is hungry says what and where to; it is the order that stands at the counter and on
    /// the shop's computer anyway (TownWorld.NextOrder), with the same pay: picking up means knowing the people, not more money.
    ///
    ///   [PIZZA]   a neighbor who has heard of a driver that is never late; a business that likes him
    ///   [STREET]  a club's garage night that knows his car
    ///   A shop that has his car on the lift says how that is coming along.
    ///
    /// Nobody picks up: Tony takes it after four rings, and nothing else happens.
    /// </summary>
    public static partial class PhoneTalk
    {
        /// <summary>id = the order's number (PizzaRun.Orders).</summary>
        public const string AboutOrder = "order";
        const int AskedTime = 1, AskedTag = 2, AskedCar = 4;

        static PizzaRun.Order OrderOf(string id) => PizzaRun.Orders.Find(o => o != null && o.state == PizzaRun.OrderState.Up && o.number.ToString() == id);

        /// <summary>The business the order is for, when the caller says his name.</summary>
        static Place OrderPlace(PizzaRun.Order o) => o.special ? null : Places.ById(o.place);
        static bool OrderKnows(Talk t) => Relations.HasStanding(t.place) && Relations.Level(t.s, t.place.id) >= 3;
        static bool OrderSour(Talk t) => Relations.HasStanding(t.place) && Relations.Level(t.s, t.place.id) <= 1;
        static bool OrderHouse(Talk t) => !t.order.special && t.order.club == "" && t.place.kind == PlaceKind.Boss;

        static string OrderStart(Talk t)
        {
            var o = t.order = OrderOf(t.call.id);
            if (o == null) return null;
            t.machine = false;   // (they called)
            var club = Clubs.ById(o.club);
            var p = OrderPlace(o);
            t.who = o.special ? "NO NAME" : club != null ? club.name : p == null ? o.name : null;
            if (p != null) t.place = p;
            t.car = p != null ? CarWhere.FirstAt(t.s, p) : null;
            return "order.hello";
        }

        static string OrderAsked(Talk t, int what, string line) { t.asked |= what; return Say(t, line, "order.hello"); }
        static bool Unasked(Talk t, int what) => (t.asked & what) == 0;

        static void BuildOrders(Action<TalkNode> N)
        {
            About(AboutOrder, id => BossId, OrderStart);

            N(new TalkNode
            {
                id = "order.hello",
                line = t => t.order.special ? "order.special" : t.order.club != "" ? "order.club"
                          : !OrderHouse(t) ? OrderKnows(t) ? "order.biz.friend" : OrderSour(t) ? "order.biz.cold" : "order.biz"
                          : BossPizza(t.s) ? "order.house.known" : "order.house",
                answers = new[]
                {
                    new TalkAnswer
                    {
                        key = "order.ok", under = t => "BY " + LifeRules.DeliveryClock(t.order.par) + ", " + MenuKit.Money(t.order.pay),
                        go = t =>
                        {
                            t.order.byPhone = true;
                            if (t.call != null) t.call.result = "taken";
                            return "order.bye";
                        },
                    },
                    new TalkAnswer { key = "order.pizza.house", tag = Pizza, when = t => Unasked(t, AskedTag) && OrderHouse(t) && BossPizza(t.s), go = t => OrderAsked(t, AskedTag, "order.pizza.house.ok") },
                    new TalkAnswer { key = "order.pizza.friend", tag = Pizza, when = t => Unasked(t, AskedTag) && OrderKnows(t), go = t => OrderAsked(t, AskedTag, "order.pizza.friend.ok") },
                    new TalkAnswer { key = "order.street", tag = Street, when = t => Unasked(t, AskedTag) && t.order.club != "" && ShopTalk.Street(t.s), go = t => OrderAsked(t, AskedTag, "order.street.ok") },
                    new TalkAnswer { key = "order.sorry", when = t => Unasked(t, AskedTag) && OrderSour(t), go = t => OrderAsked(t, AskedTag, "order.sorry.ok") },
                    new TalkAnswer
                    {
                        key = "order.mycar", when = t => Unasked(t, AskedCar) && t.car != null,
                        go = t =>
                        {
                            var c = t.Case;
                            return OrderAsked(t, AskedCar, c == null || c.state <= ShopTalk.Looking ? "order.mycar.look" : c.state == ShopTalk.Estimate ? "order.mycar.list"
                                                         : c.state == ShopTalk.Working ? "order.mycar.lift" : "order.mycar.done");
                        },
                    },
                    new TalkAnswer { key = "order.time", when = t => Unasked(t, AskedTime), go = t => OrderAsked(t, AskedTime, "order.time.ok") },
                },
            });
            N(new TalkNode
            {
                id = "order.bye", line = t => t.order.special ? "order.bye.special" : OrderHouse(t) ? "order.bye" : "order.bye.biz",
                note = t => PizzaRun.ShopComputer ? "note.order.computer" : "note.order.counter",
                answers = new[] { new TalkAnswer { key = "order.go", go = t => null } },
            });
        }

        static readonly string[] small = { "no", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten" };
        static string Small(int n) => n >= 0 && n < small.Length ? small[n] : n.ToString();

        /// <summary>The words in braces that only somebody hungry says.</summary>
        static string OrderWord(Talk t, string w)
        {
            var o = t.order;
            if (o == null || !w.StartsWith("order.", StringComparison.Ordinal)) return null;
            switch (w)
            {
                case "order.what":
                    return (o.Boxes == 1 ? "one pizza" : Small(o.Boxes) + " pizzas") + (o.bottles == 0 ? "" : o.bottles == 1 ? " and a 2 liter" : " and " + Small(o.bottles) + " 2 liters");
                case "order.to": return o.address != "" ? Title(o.address) : o.name != "" && t.place.kind == PlaceKind.Boss ? Title(o.name) : "our front door";
                case "order.who": return Title(t.who ?? t.place.name);
                case "order.time": { int m = UnityEngine.Mathf.Max(1, UnityEngine.Mathf.RoundToInt(o.par / 60f)); return m == 1 ? "one minute" : Small(m) + " minutes"; }
            }
            return null;
        }

        static void OrderFacts(Talk t, List<string[]> rows)
        {
            var o = t.order;
            rows.Add(new[] { "PIZZAS", o.Boxes.ToString() });
            if (o.bottles > 0) rows.Add(new[] { "2 LITERS", o.bottles.ToString() });
            if (o.address != "") rows.Add(new[] { "TO", o.address });
            rows.Add(new[] { "THE TICKET", MenuKit.Money(o.pay) });
            rows.Add(new[] { "FOR MORE, BEAT", LifeRules.DeliveryClock(o.par) });
        }
    }
}
