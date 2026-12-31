using System;
using System.Collections.Generic;
using UnityEngine;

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

        /// <summary>
        /// The cars he can order parts for here: the ones that stand there (the one the call is about first), then those at home.
        /// life152 (owner, 12-31, slide 7): with a car of his at the shop the answer meant that car and never asked. He had his other
        /// Chevrolet in mind, and $64,142 of parts went on the wrong one.
        /// </summary>
        static List<OwnedCar> PartsCars(Talk t)
        {
            var l = new List<OwnedCar>();
            void Add(OwnedCar x)
            {
                var at = CarWhere.StandPlace(t.s, x);
                if (x != null && !l.Contains(x) && CarCatalog.Get(x) != null && (at == null || at.id == t.place.id) && CarWhere.RefuseWork(t.s, x, CarWhere.VenueMechanic, counter: false) == null) l.Add(x);
            }
            if (t.car != null) Add(t.car);
            foreach (var x in t.s.cars) if (x != null && CarWhere.Away(t.s, x)) Add(x);
            foreach (var x in AtHome(t.s)) Add(x);
            return l;
        }

        static string PartsAsk(Talk t) { var l = PartsCars(t); t.page = 0; return l.Count == 1 ? Parts(t, l[0]) : "parts.which"; }

        static TalkAnswer PartsHello => new TalkAnswer { key = "parts", live = true, when = t => Builds(t.place) && PartsCars(t).Count > 0, go = PartsAsk };

        static TalkAnswer PartsHere => new TalkAnswer { key = "parts", live = true, spare = 2, when = t => Builds(t.place) && PartsCars(t).Count > 0, go = PartsAsk };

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
                    var cars = PartsCars(t);
                    int fit = cars.Count > MaxAnswers - 1 ? MaxAnswers - 2 : MaxAnswers - 1, pages = Mathf.Max(1, (cars.Count + fit - 1) / fit);
                    for (int i = t.page % pages * fit; i < cars.Count && l.Count < fit; i++)
                    {
                        var car = cars[i];
                        l.Add(new TalkAnswer
                        {
                            key = "car", words = tt => CarToldFirst(tt.s.cars, car), go = tt => Parts(tt, car),
                            under = tt => CarWhere.Away(tt.s, car) ? "IT IS THERE" : WorkOrder.TowFor(tt.s, car) > 0 ? "AT HOME  ·  TRUCK " + MenuKit.Money(WorkOrder.TowFor(tt.s, car)) : "OUTSIDE",
                        });
                    }
                    if (pages > 1) l.Add(new TalkAnswer { key = "pick.more", go = tt => { tt.page++; return tt.node; } });
                    return l;
                },
                answers = new[] { new TalkAnswer { key = "never", go = t => null } },
            });
            var thanks = new TalkAnswer { key = "thanks", go = t => null };
            var more = new TalkAnswer { key = "parts.more", when = t => t.car != null, go = t => Parts(t, t.car) };
            var another = new TalkAnswer { key = "parts.other", when = t => PartsCars(t).Count > 1, go = t => { t.page = 0; return "parts.which"; } };
            N(new TalkNode { id = "parts.booked", line = t => "shop.parts.booked", answers = new[] { thanks, more, another } });
            N(new TalkNode { id = "parts.none", line = t => "shop.parts.none", answers = new[] { more, another, thanks } });
        }

        /// <summary>"Friday morning": when all of the work on this car is done.</summary>
        static string PartsWhen(Talk t)
        {
            var job = CarWhere.AwayJob(t.s, t.car);
            return job == null ? "soon" : WhenSay(t.s, job.readyDay * LifeRules.SlotCount + job.readySlot);
        }
    }
}
