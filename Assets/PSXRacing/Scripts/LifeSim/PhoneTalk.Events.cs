using System;
using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// SIGNING UP IS A CALL (owner, 2026-12-25: "Signing up for events, or calling a business from the computer should have the
    /// character pick up a 90s cordless phone and dial"). The organizer says when the next running is and asks for the car; he
    /// says the fee, takes it, and the races are in the calendar. That fee is the one thing in the game paid on the phone.
    ///
    ///   No car the event takes: he says so, the entry stands all the same (what the old pop-up said).
    ///   [REGULAR] / [STREET] / [TRACK]: a fifth off, once a call, for somebody who has run it before, or whose name he knows.
    ///   A street event that has never heard of him: [PIZZA] / [STREET] somebody they know sent him (Events.Vouch), [CASH] twice
    ///   the fee, or [TRACK] a name from the other side. Nobody and nothing: no, and what is missing is said in words.
    /// </summary>
    public static partial class PhoneTalk
    {
        const float EventBreak = 0.8f;
        /// <summary>For twice the fee a street organizer has heard of somebody with half the name he asks for.</summary>
        const float EventBuyIn = 0.5f;

        /// <summary>What he pays: the fee, less the break, or twice of it.</summary>
        public static int EventFee(Talk t) => t.ev == null ? 0 : t.fee > 0 ? t.fee : Events.FeeFor(t.s, t.ev);

        /// <summary>The organizer's words: the street's or the track's.</summary>
        static string Ev(Talk t, string key) => (t.ev.street ? "ev.st." : "ev.") + key;

        /// <summary>Has he run this event before (a running that was finished, not one he withdrew from)?</summary>
        static bool EventRegular(LifeState s, EventDef ev) => s.evEntries != null && s.evEntries.Exists(e => e != null && e.id == ev.id && e.closed && !e.withdrawn);

        static bool EventRepShort(LifeState s, EventDef ev) => Events.RepFor(s, ev) < ev.repNeed;

        /// <summary>Nothing but his name is missing, and there is something he can say about that.</summary>
        public static bool EventMayAsk(LifeState s, EventDef ev) =>
            s != null && ev != null && ev.street && EventRepShort(s, ev) && Events.SignUpRefusal(s, ev, ev.fee, true) == null && (Events.Vouch(s, ev) != null || EventBribe(s, ev) || ShopTalk.Track(s));

        /// <summary>Why he is not on the list, in words: his name (never the number he needs), or what the page says.</summary>
        static string EventNoNote(Talk t) =>
            !Events.Visible(t.s, t.ev) || t.ev.street && EventRepShort(t.s, t.ev) ? "note.ev.noname" : EventRepShort(t.s, t.ev) ? "note.ev.fewraces" : "note.event.no";

        static bool EventBribe(LifeState s, EventDef ev) => Events.RepFor(s, ev) >= ev.repNeed * EventBuyIn && s.money >= ev.fee * 2;

        /// <summary>The cars he can say he brings: the ones the event takes, the one he drives first.</summary>
        static List<OwnedCar> EventCars(Talk t)
        {
            var l = new List<OwnedCar>();
            foreach (var c in t.s.cars) if (c != null && Events.CarRefusal(t.ev, c) == null && !CrashFates.Undrivable(c)) l.Add(c);
            int at = l.IndexOf(t.s.ActiveCar);
            if (at > 0) { l.RemoveAt(at); l.Insert(0, t.s.ActiveCar); }
            return l;
        }

        static string EventStart(Talk t)
        {
            t.ev = Events.ById(t.call.id) ?? t.place.ev;
            if (t.ev == null) return null;
            if (Events.ActiveEntry(t.s, t.ev) != null) return "ev.in";
            if (Events.SignUpRefusal(t.s, t.ev) == null) return "ev.hello";
            return EventMayAsk(t.s, t.ev) ? "ev.who" : "ev.no";
        }

        static void BuildEvents(Action<TalkNode> N)
        {
            About(PhoneLine.AboutEvent, id => "event:" + id, EventStart);

            var later = new TalkAnswer { key = "ev.later", go = t => null };
            var there = new TalkAnswer { key = "ev.there", go = t => null };

            N(new TalkNode
            {
                id = "ev.hello", line = t => Ev(t, Events.HasEligibleCar(t.s, t.ev) ? "hello" : "nocar"),
                note = t => Events.HasEligibleCar(t.s, t.ev) ? "note.ev.rule" : "note.ev.nocar",
                more = t =>
                {
                    var l = new List<TalkAnswer>();
                    var cars = EventCars(t);
                    for (int i = 0; i < cars.Count && l.Count < 4; i++)
                    {
                        var car = cars[i];
                        l.Add(new TalkAnswer { key = "ev.car", words = tt => PhoneTexts.Get(tt.place, "ask.ev.car", 0).Replace("{car}", CarTold(cars, car)), go = tt => { tt.car = car; return "ev.fee"; } });
                    }
                    return l;
                },
                answers = new[]
                {
                    new TalkAnswer { key = "ev.anycar", when = t => Events.HasEligibleCar(t.s, t.ev), go = t => { t.car = null; return "ev.fee"; } },
                    new TalkAnswer { key = "ev.findone", when = t => !Events.HasEligibleCar(t.s, t.ev), go = t => { t.car = null; return "ev.fee"; } },
                    later,
                },
            });

            string Break(Talk t)
            {
                t.fee = Mathf.Max(5, Mathf.RoundToInt(EventFee(t) * EventBreak / 5f) * 5);
                t.dealt = true;
                return Say(t, Ev(t, "break"), "ev.fee");
            }
            bool Open(Talk t) => !t.dealt && t.ev.fee >= 25;
            N(new TalkNode
            {
                id = "ev.fee", line = t => Ev(t, "fee"), note = t => "note.ev.fee",
                answers = new[]
                {
                    new TalkAnswer
                    {
                        key = "ev.pay", under = t => MenuKit.Money(EventFee(t)) + " NOW",
                        go = t =>
                        {
                            if (!Events.SignUp(t.s, t.ev, out _, EventFee(t), true)) return "ev.no";   // (spent since he picked up)
                            if (t.call != null) t.call.result = "signed";
                            t.door = "maps";
                            return "ev.done";
                        },
                    },
                    new TalkAnswer { key = "ev.break.regular", tag = Regular, when = t => Open(t) && EventRegular(t.s, t.ev), go = Break },
                    new TalkAnswer { key = "ev.break.street", tag = Street, when = t => Open(t) && t.ev.street && ShopTalk.Street(t.s) && !EventRegular(t.s, t.ev), go = Break },
                    new TalkAnswer { key = "ev.break.track", tag = Track, when = t => Open(t) && !t.ev.street && ShopTalk.Track(t.s) && !EventRegular(t.s, t.ev), go = Break },
                    later,
                },
            });
            N(new TalkNode { id = "ev.done", line = t => Ev(t, "done"), note = t => PcSites.On ? "note.ev.done" : "note.ev.done.plain", answers = new[] { there } });

            // ---- it cannot be, and he says why ----
            N(new TalkNode { id = "ev.no", line = t => Ev(t, "no"), note = EventNoNote, answers = new[] { new TalkAnswer { key = "thanks", go = t => null } } });
            N(new TalkNode { id = "ev.in", line = t => Ev(t, "in"), answers = new[] { there } });

            // ---- the street does not know the name ----
            N(new TalkNode
            {
                id = "ev.who", line = t => "ev.st.who", note = t => "note.ev.who",
                answers = new[]
                {
                    new TalkAnswer
                    {
                        key = "ev.who.sent", tag = Pizza, when = t => { var p = Events.Vouch(t.s, t.ev); return p != null && p.kind != PlaceKind.Club; },
                        go = t => { t.dealt = true; return Say(t, "ev.st.who.sent", "ev.hello"); },
                    },
                    new TalkAnswer
                    {
                        key = "ev.who.club", tag = Street, when = t => { var p = Events.Vouch(t.s, t.ev); return p != null && p.kind == PlaceKind.Club; },
                        go = t => { t.dealt = true; return Say(t, "ev.st.who.sent", "ev.hello"); },
                    },
                    new TalkAnswer { key = "ev.who.cash", tag = Cash, when = t => EventBribe(t.s, t.ev), under = t => MenuKit.Money(t.ev.fee * 2), go = t => { t.fee = t.ev.fee * 2; t.dealt = true; return Say(t, "ev.st.who.cash", "ev.hello"); } },
                    new TalkAnswer { key = "ev.who.track", tag = Track, when = t => ShopTalk.Track(t.s), go = t => { t.dealt = true; return Say(t, "ev.st.who.track", "ev.hello"); } },
                    later,
                },
            });
        }

        /// <summary>The words in braces that only an organizer says.</summary>
        static string EventWord(Talk t, string w)
        {
            var ev = t.ev;
            if (ev == null || w.Length < 4 || w[0] != 'e' || w[1] != 'v' || w[2] != '.') return null;
            var entry = Events.ActiveEntry(t.s, ev);
            int run = entry != null ? entry.edition : Events.OpenEdition(ev, Duty.NowOrd(t.s));
            switch (w)
            {
                case "ev.fee": return MenuKit.Money(EventFee(t));
                case "ev.fee2": return MenuKit.Money(ev.fee * 2);
                case "ev.day": return DaySay(t.s, Events.RaceDay(ev, run, 0));
                case "ev.races": return ev.drag ? "eight cars, three rounds" : ev.races.Length == 1 ? "one race" : ev.races.Length == 2 ? "two races" : ev.races.Length == 3 ? "three races" : ev.races.Length + " races";
                case "ev.acar": return t.car != null ? An(CarWord(t.car)) : "whatever you find";
                case "ev.friend": { var p = Events.Vouch(t.s, ev); return p != null ? Title(p.name).Replace("The ", "the ") : "A friend"; }
                case "ev.left": return MenuKit.Money(t.s.money);
            }
            return null;
        }

        static void EventFacts(Talk t, List<string[]> rows)
        {
            var ev = t.ev;
            var entry = Events.ActiveEntry(t.s, ev);
            int run = entry != null ? entry.edition : Events.OpenEdition(ev, Duty.NowOrd(t.s));
            for (int r = 0; r < ev.races.Length && r < 3; r++)
            {
                int d = Events.RaceDay(ev, run, r);
                rows.Add(new[] { ev.races.Length == 1 ? "THE RACE" : "RACE " + (r + 1), LifeRules.WeekDayNames[LifeRules.WeekCol(d)] + " " + LifeRules.LogDate(d).ToUpperInvariant() });
            }
            rows.Add(new[] { entry != null ? "ENTRY PAID" : "ENTRY", MenuKit.Money(entry != null ? entry.fee : EventFee(t)) });
            if (ev.prizes != null && ev.prizes.Length > 0) rows.Add(new[] { ev.races.Length == 1 ? "FIRST PLACE" : "FIRST PLACE, EACH", MenuKit.Money(ev.prizes[0]) });
            if (ev.bonus > 0) rows.Add(new[] { "WIN ALL OF THEM", "+" + MenuKit.Money(ev.bonus) });
        }
    }
}
