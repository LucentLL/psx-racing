using System;
using System.Collections.Generic;

namespace PSXRacing.LifeSim
{
    /// <summary>The dyno's number (2026-12-26): which car, which block, what it costs. Nothing is paid here.</summary>
    public static partial class PhoneTalk
    {
        static string DynoStart(Talk t) { DynoShop.Tidy(t.s); return DynoShop.Booked(t.s) ? "dyno.booked" : "dyno.hello"; }
        static OwnedCar DynoBookedCar(Talk t) => DynoShop.Booked(t.s) ? DynoShop.CarOf(t.s) : null;

        /// <summary>What a car or a block is up against, small letters under the answer.</summary>
        static string DynoClash(LifeState s, int ord)
        {
            int day = ord / LifeRules.SlotCount, slot = ord % LifeRules.SlotCount;
            var due = Duty.At(s, day, slot);
            if (due.Count > 0) return "YOU HAVE " + Duty.Word(due[0]) + " THEN";
            return "TAKES ONE BLOCK";
        }

        static void BuildDyno(Action<TalkNode> N)
        {
            var never = new TalkAnswer { key = "never", go = t => null, spare = 1 };
            var what = new TalkAnswer { key = "dyno.what", live = true, go = t => { t.say = "dyno.what"; return t.node; } };
            N(new TalkNode
            {
                id = "dyno.hello", line = t => "dyno.hello", note = t => t.machine ? "note.tape" : null,
                answers = new[]
                {
                    new TalkAnswer
                    {
                        key = "dyno.book", when = t => t.s.cars.Count > 0,
                        go = t =>
                        {
                            var can = t.s.cars.FindAll(c => DynoShop.No(t.s, c) == null);
                            if (can.Count == 0) return Say(t, "dyno.nocar", t.node);
                            if (t.s.cars.Count == 1) { t.car = can[0]; return "dyno.when"; }
                            return "dyno.which";
                        },
                    },
                    what, never,
                },
            });
            N(new TalkNode
            {
                id = "dyno.which", line = t => "shop.which",
                more = t =>
                {
                    var l = new List<TalkAnswer>();
                    // (the ones that can come first: a big garage has more cars than a call has answers)
                    var cars = new List<OwnedCar>(t.s.cars.FindAll(c => DynoShop.No(t.s, c) == null));
                    cars.AddRange(t.s.cars.FindAll(c => DynoShop.No(t.s, c) != null));
                    foreach (var x in cars)
                    {
                        if (l.Count >= MaxAnswers - 1) break;
                        var car = x;
                        l.Add(new TalkAnswer
                        {
                            key = "car", words = tt => CarTold(tt.s.cars, car), under = _ => DynoShop.No(t.s, car) ?? "READY TO GO",
                            go = tt => { if (DynoShop.No(tt.s, car) != null) return Say(tt, "dyno.nocar", tt.node); tt.car = car; return "dyno.when"; },
                        });
                    }
                    return l;
                },
                answers = new[] { never },
            });
            N(new TalkNode
            {
                id = "dyno.when", line = t => "dyno.when", note = t => t.s.money < DynoShop.Price ? "note.dyno.cash" : null,
                more = t =>
                {
                    var l = new List<TalkAnswer>();
                    int now = Duty.NowOrd(t.s);
                    foreach (int o in DynoShop.Times(t.s, !t.machine && !DynoShop.Out(t.s) && t.s.money >= DynoShop.Price))
                    {
                        int ord = o;
                        l.Add(new TalkAnswer
                        {
                            key = "dyno.time", words = tt => ord == now ? Fill(tt, PhoneTexts.Get(tt.place, "ask.dyno.now", 0)) : Capitals(WhenSay(tt.s, ord)) + ".",
                            under = tt => DynoClash(tt.s, ord),
                            go = tt =>
                            {
                                DynoShop.Book(tt.s, tt.car, ord);
                                if (ord == now) { tt.door = "dyno"; return tt.node; }
                                return Say(tt, tt.machine ? "shop.tape" : "dyno.ok", "dyno.bye");
                            },
                        });
                    }
                    return l;
                },
                answers = new[] { never },
            });
            N(new TalkNode { id = "dyno.bye", line = t => "dyno.bye", answers = new[] { new TalkAnswer { key = "thanks", go = t => null } } });
            N(new TalkNode
            {
                id = "dyno.booked", line = t => { t.car = DynoBookedCar(t) ?? t.car; return "dyno.booked"; }, note = t => t.s.money < DynoShop.Price ? "note.dyno.cash" : t.machine ? "note.tape" : null,
                answers = new[]
                {
                    new TalkAnswer
                    {
                        key = "dyno.now", under = t => "TAKES ONE BLOCK", when = t => DynoShop.DueNow(t.s) && !DynoShop.Out(t.s) && DynoShop.No(t.s, DynoBookedCar(t)) == null && t.s.money >= DynoShop.Price,
                        go = t => { t.door = "dyno"; return t.node; },
                    },
                    new TalkAnswer { key = "dyno.move", go = t => { t.car = DynoBookedCar(t); return t.car != null && DynoShop.No(t.s, t.car) == null ? "dyno.when" : "dyno.which"; } },
                    what,
                    new TalkAnswer { key = "dyno.cancel", go = t => { DynoShop.Forget(t.s); return Say(t, t.machine ? "shop.tape" : "shop.notcoming", "dyno.bye"); } },
                    new TalkAnswer { key = "thanks", go = t => null },
                },
            });
        }
    }
}
