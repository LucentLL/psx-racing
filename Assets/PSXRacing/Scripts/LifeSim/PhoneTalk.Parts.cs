using System;
using System.Collections.Generic;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// PARTS AND TUNING ON THE PHONE (owner, 2026-12-30, slide 3). The answer stands in every talk with a shop that builds cars; it
    /// leads to the parts shop's own pages with the shop on the line (LifeHomeScreen.WorkOrder.cs), and what was picked there comes
    /// back here as the matter <see cref="AboutParts"/>: "yes|car" booked, "no|car" not.
    /// </summary>
    public static partial class PhoneTalk
    {
        public const string AboutParts = "parts";

        static bool Builds(Place p) => p != null && CarWhere.VenueOfKind(p.kind) == CarWhere.VenueMechanic;

        static string Parts(Talk t, OwnedCar car) { t.car = car; t.door = "parts"; return t.node; }

        /// <summary>With nothing of his there: one of the cars at home.</summary>
        static TalkAnswer PartsHello => new TalkAnswer
        {
            key = "parts", live = true, when = t => Builds(t.place) && AtHome(t.s).Count > 0,
            go = t => { var h = AtHome(t.s); return h.Count == 1 ? Parts(t, h[0]) : "parts.which"; },
        };

        /// <summary>About the car that stands there.</summary>
        static TalkAnswer PartsHere => new TalkAnswer
        {
            key = "parts", live = true, spare = 2, when = t => Builds(t.place) && t.car != null && CarWhere.RefuseWork(t.s, t.car, CarWhere.VenueMechanic, counter: false) == null,
            go = t => Parts(t, t.car),
        };

        static void BuildParts(Action<TalkNode> N)
        {
            About(AboutParts, id => "mechanic", t =>
            {
                string[] w = (t.call.id ?? "").Split('|');
                t.car = w.Length > 1 ? t.s.FindCar(w[1]) : null;
                if (t.car == null) return null;
                return w[0] == "yes" ? "parts.booked" : "parts.none";
            });
            N(new TalkNode
            {
                id = "parts.which", line = t => "shop.which",
                more = t =>
                {
                    var l = new List<TalkAnswer>();
                    foreach (var x in AtHome(t.s))
                    {
                        if (l.Count >= MaxAnswers - 1) break;
                        var car = x;
                        l.Add(new TalkAnswer { key = "car", words = tt => CarToldFirst(AtHome(tt.s), car), go = tt => Parts(tt, car) });
                    }
                    return l;
                },
                answers = new[] { new TalkAnswer { key = "never", go = t => null } },
            });
            var thanks = new TalkAnswer { key = "thanks", go = t => null };
            var more = new TalkAnswer { key = "parts.more", when = t => t.car != null, go = t => Parts(t, t.car) };
            N(new TalkNode { id = "parts.booked", line = t => "shop.parts.booked", answers = new[] { thanks, more } });
            N(new TalkNode { id = "parts.none", line = t => "shop.parts.none", answers = new[] { more, thanks } });
        }

        /// <summary>"Friday morning": when all of the work on this car is done.</summary>
        static string PartsWhen(Talk t)
        {
            var job = CarWhere.AwayJob(t.s, t.car);
            return job == null ? "soon" : WhenSay(t.s, job.readyDay * LifeRules.SlotCount + job.readySlot);
        }
    }
}
