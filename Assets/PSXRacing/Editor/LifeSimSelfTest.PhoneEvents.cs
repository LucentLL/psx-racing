using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using PSXRacing.Devices;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    public static partial class LifeSimSelfTest
    {
        /// <summary>ONE PHONE (owner, 2026-12-25: "one phone, nokia that has a charging base"): the desk and the call together show one
        /// handset at every step, and the base is lit only with the phone in it.</summary>
        static void TestOnePhone() { OnePhoneAt(false); OnePhoneAt(true); }

        static void OnePhoneAt(bool shop)
        {
            Line(shop ? "one phone at the restaurant: on its boxes or in the hand" : "one phone: in its base or in the hand");
            bool deskWas = DeskSet.On;
            var root = new GameObject("OnePhoneTest");
            var mat = new Material(Shader.Find("PSX/Lit") ?? Shader.Find("Universal Render Pipeline/Lit"));
            PcRoom room = null;
            try
            {
                DeskSet.On = true;
                room = PcRoom.Build(root.transform, mat, shop);
                Check(room != null && room.Set, "the desk stands, with its phone");
                if (room == null) return;
                var o = PhoneOver.Make(root.transform);
                void Now(string when, bool inBase)
                {
                    room.Tick();
                    int n = root.GetComponentsInChildren<PhoneHandset>().Length;
                    Check(n == 1 && room.PhoneHome == inBase && room.ChargeLit == (inBase && !shop), when + ": one phone, " + (inBase ? "in its base, the light on" : "in the hand, the base empty and dark"), n + (room.PhoneHome ? ", home" : ", out") + (room.ChargeLit ? ", lit" : ", dark"));
                }
                Now("nobody calls", true);
                o.Show(); o.Ring(false);
                Now("he takes it", false);
                o.Hide();
                Now("he hangs up", true);
                o.Show(); o.Ring(true, true);
                Now("it rings on the desk before him", true);
                o.Ring(false, true);
                Now("he picks it up", false);
                o.Hide();
                Now("and hangs up", true);
                o.Show(); o.Ring(true, false);
                Now("it rings and no desk is in sight", false);
                o.Hide();
                Now("he lets it ring", true);
                o.Show(); o.Ring(true, true); o.Hide();
                Now("it rang on the desk and nobody came", true);
            }
            finally
            {
                room?.Dispose();
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(mat);
                DeskSet.On = deskWas;
            }
        }

        /// <summary>WHICH CAR (2026-12-26, "My Honda Civic." three times): where he chooses, no two answers read the same, and none says more than it takes.</summary>
        static void TestCarsTold()
        {
            Line("which car: the names he chooses from on the phone");
            OwnedCar Of(CarSpec x, float miles, string skin = "") => new OwnedCar { id = "told" + miles, specId = x.id, displayName = x.name, odoMiles = miles, paintSkin = skin };
            int groups = 0, cars = 0;
            string same = "", raw = "", longest = "";
            foreach (var g in CarCatalog.All.GroupBy(x => PhoneTalk.CarWord(x.name)))
            {
                var l = g.Select(x => Of(x, 60000f)).ToList();
                if (l.Count == 1) { if (PhoneTalk.CarTold(l, l[0]) != g.Key) raw += g.Key + "; "; continue; }
                groups++; cars += l.Count;
                var said = l.Select(c => PhoneTalk.CarTold(l, c)).ToList();
                foreach (var two in said.GroupBy(w => w).Where(w => w.Count() > 1)) same += two.Key + "; ";
                foreach (var w in said) { if (w.IndexOfAny(new[] { '`', '(', ')', '{' }) >= 0 || !w.Contains(g.Key)) raw += w + "; "; if (w.Length > longest.Length) longest = w; }
            }
            Check(same == "", groups + " names that several cars have, " + cars + " cars: every one reads differently", same);
            Check(raw == "", "the name is in it, a car alone has just the name, nothing of the catalog's writing", raw);
            Line("       the longest: " + longest);
            var spec = CarCatalog.All.First(x => { var d = Paint.DefFor(x); return d != null && d.skinNames != null && d.skinNames.Select((n, i) => Showroom.PaintName(d, i)).Where(n => n != null).Distinct().Count() > 1; });
            var def = Paint.DefFor(spec);
            var skins = Enumerable.Range(0, def.skinNames.Length).Where(i => Showroom.PaintName(def, i) != null).GroupBy(i => Showroom.PaintName(def, i)).Take(2).Select(i => def.skinNames[i.First()]).ToList();
            var painted = new List<OwnedCar> { Of(spec, 60000f, skins[0]), Of(spec, 60000f, skins[1]) };
            string a = PhoneTalk.CarTold(painted, painted[0]), b = PhoneTalk.CarTold(painted, painted[1]), word = PhoneTalk.CarWord(spec.name);
            Check(a != b && a.EndsWith(" " + word) && b.EndsWith(" " + word), "two alike but for the paint: the color and no more", a + " / " + b);
            var driven = new List<OwnedCar> { Of(spec, 60000f), Of(spec, 84000f) };
            Check(PhoneTalk.CarTold(driven, driven[1]) == word + " with 84,000 miles", "alike in the paint too: the miles", PhoneTalk.CarTold(driven, driven[1]));
            var twins = new List<OwnedCar> { Of(spec, 60000f), Of(spec, 60000f), Of(spec, 60000f) };
            Check(twins.Select(c => PhoneTalk.CarTold(twins, c)).Distinct().Count() == 3, "alike in everything: the first, the second, the third", string.Join(" / ", twins.Select(c => PhoneTalk.CarTold(twins, c))));
        }

        static Talk PvCall(EventDef ev) => PhoneTalk.Open(ptS, new PhoneCall { place = "event:" + ev.id, matter = PhoneLine.AboutEvent, id = ev.id });

        /// <summary>SIGNING UP IS A CALL (PC144): the organizer, the fee, the calendar; what lets the player ask for less; the street that does not know him.</summary>
        static void PmEvents()
        {
            var rookie = Events.ById("rookie");
            PtCareer(3000);
            var s = ptS;
            foreach (var ev in Events.All) Check(PhoneTalk.WhoFor(PhoneLine.AboutEvent, ev.id) == "event:" + ev.id && !string.IsNullOrEmpty(Places.ById("event:" + ev.id).phone), "somebody has a number for " + ev.name);
            var t = PvCall(rookie);
            Check(t.node == "ev.hello" && t.Answers().Count >= 2 && !t.Said.Contains("{"), "THE ROOKIE CUP picks up", t.Said);
            bool fits = Events.HasEligibleCar(s, rookie);
            t.Choose(t.Answers()[0]);
            Check(t.node == "ev.fee" && t.Said.Contains(MenuKit.Money(rookie.fee)) && t.Answers()[0].key == "ev.pay" && t.Answers()[0].tag == null, "the fee is said, and SIGN ME UP is the first answer", Offers(t));
            Check(!t.Answers().Exists(a => a.tag != null), "nothing to ask for less with yet", Offers(t));
            int cash = s.money;
            Say(t, "ev.pay");
            var e = Events.ActiveEntry(s, rookie);
            Check(e != null && e.fee == rookie.fee && s.money == cash - rookie.fee && t.node == "ev.done" && t.call.result == "signed" && t.door == "maps", "signed up: the fee once, the calendar, the maps", t.Said);
            int races = Enumerable.Range(0, rookie.races.Length).Count(r => Events.PlaceOf(e, r) == Events.Pending);
            Check(races == rookie.races.Length, "every race of it is open", races);
            Check(PvCall(rookie).node == "ev.in", "calling again: he is on the list", PvCall(rookie).Said);
            // a second call cannot pay twice
            cash = s.money;
            Check(!Events.SignUp(s, rookie, out _, rookie.fee, true) && s.money == cash, "and pays nothing twice");

            // ---- no car it takes ----
            PtCareer(3000);
            s = ptS; s.racingRep = 100f;
            var none = Events.All.FirstOrDefault(x => !x.street && !Events.HasEligibleCar(s, x) && Events.SignUpRefusal(s, x) == null);
            Check(none != null, "an event his cars do not fit");
            if (none != null)
            {
                t = PvCall(none);
                Check(t.node == "ev.hello" && t.Note.Contains("You don't own a car they take") && Offered(t, "ev.findone") && Offered(t, "ev.later"), "no car fits: a line of the talk, not a pop-up", t.Note);
                Say(t, "ev.findone");
                Say(t, "ev.pay");
                e = Events.ActiveEntry(s, none);
                Check(e != null && !e.hadCar, "and he can sign up all the same");
            }

            // ---- a fifth off, once ----
            PtCareer(3000);
            s = ptS;
            s.evEntries.Add(new EventEntry { id = rookie.id, edition = -5, closed = true });
            t = PvCall(rookie);
            t.Choose(t.Answers()[0]);
            var regular = t.Answers().Find(a => a.key == "ev.break.regular");
            if (rookie.fee >= 25)
            {
                Check(regular != null && regular.tag == PhoneTalk.Regular && t.Answers()[0].key == "ev.pay", "[REGULAR] he has run it before", Offers(t));
                Say(t, "ev.break.regular");
                int less = PhoneTalk.EventFee(t);
                Check(less < rookie.fee && less >= rookie.fee * 0.7f && t.Said.Contains(MenuKit.Money(less)) && !t.Answers().Exists(a => a.tag != null), "a fifth off, said, and only once", t.Said);
                cash = s.money;
                Say(t, "ev.pay");
                Check(Events.ActiveEntry(s, rookie) != null && Events.ActiveEntry(s, rookie).fee == less && s.money == cash - less, "that is what he pays", MenuKit.Money(cash - s.money));
            }

            // ---- a street event that has never heard of him ----
            // (one that asks for more than being on the lists does: the FRIDAY NIGHT RUN is only seen by somebody with all the name it asks for)
            var street = Events.All.Where(x => x.street && x.listed && x.repNeed > Events.StreetListRep * 2).OrderBy(x => x.repNeed).First();
            PtCareer(3000);
            s = ptS;
            s.streetRep = Events.StreetListRep;
            t = PvCall(street);
            Check(t.node == "ev.no" && !PhoneTalk.EventMayAsk(s, street), "a street event, on the lists and no more: no", t.Said + " / " + t.Note);
            s.streetRep = street.repNeed * 0.6f;
            t = PvCall(street);
            Check(t.node == "ev.who" && Offered(t, "ev.who.cash"), "half a name: twice the fee is an answer", Offers(t));
            var pay = t.Answers().Find(a => a.key == "ev.who.cash");
            Check(pay != null && pay.under(t) == MenuKit.Money(street.fee * 2), "and the sum stands beside it before he says it", pay?.under(t));
            Say(t, "ev.who.cash");
            t.Choose(t.Answers()[0]);
            cash = s.money;
            Check(t.node == "ev.fee" && t.Said.Contains(MenuKit.Money(street.fee * 2)), "said again before he pays", t.Said);
            Say(t, "ev.pay");
            Check(Events.ActiveEntry(s, street) != null && s.money == cash - street.fee * 2, "he is in for twice the fee", MenuKit.Money(cash - s.money));
            PtCareer(3000);
            s = ptS;
            s.streetRep = Events.StreetListRep; s.racingRep = 100f;
            t = PvCall(street);
            Check(t.node == "ev.who" && Offered(t, "ev.who.track") && !Offered(t, "ev.who.cash"), "[TRACK] a name from the other side", Offers(t));
            Say(t, "ev.who.track");
            t.Choose(t.Answers()[0]);
            cash = s.money;
            Say(t, "ev.pay");
            Check(Events.ActiveEntry(s, street) != null && s.money == cash - street.fee, "in, for the fee");

            // ---- word of mouth: the first event on the lists, for somebody who is not on them yet ----
            bool overWas = PhoneLine.On;
            PhoneLine.On = true;
            try
            {
                var first = Events.ById("fridaynight");
                PtCareer(3000);
                s = ptS; s.streetRep = 0f; s.racingRep = 0f;
                t = PvCall(first);
                Check(!Events.Visible(s, first) && t.node == "ev.no" && !t.Note.Any(char.IsDigit) && t.Note.Contains("name"), "nobody knows him: no, and the reason in words", t.Said + " / " + t.Note);
                Relations.Knock(s, "mechanic", 1000);
                t = PvCall(first);
                Check(Events.Visible(s, first) && t.node == "ev.who" && Offered(t, "ev.who.sent") && !Offered(t, "ev.who.cash") && !t.Note.Any(char.IsDigit), "[PIZZA] a business that likes him", Offers(t) + " / " + t.Note);
                Check(!Events.All.Any(x => x.street && x != first && Events.Visible(s, x)), "the bigger ones stay where they were");
                Say(t, "ev.who.sent");
                t.Choose(t.Answers()[0]);
                cash = s.money;
                Say(t, "ev.pay");
                Check(Events.ActiveEntry(s, first) != null && s.money == cash - first.fee, "in, for the fee", t.Said);
                PtCareer(3000);
                s = ptS; s.streetRep = s.racingRep = 95f;
                var club = Clubs.All.First(k => !k.elite && Clubs.OwnsQualifying(ptS, k));   // (one that takes the car he owns)
                Clubs.Invite(s, club, "test");
                string into = Clubs.Join(s, club);
                s.streetRep = s.racingRep = 0f;
                t = PvCall(first);
                Check(t.node == "ev.who" && Offered(t, "ev.who.club") && !Offered(t, "ev.who.sent"), "[STREET] a club he runs with", into ?? Offers(t));
                PhoneLine.On = false;
                Check(!Events.Visible(s, first), "the row OFF: the lists as they were");
            }
            finally { PhoneLine.On = overWas; }

            // ---- the reasons it cannot be ----
            PtCareer(0);
            s = ptS;
            t = PvCall(rookie);
            Check(rookie.fee == 0 || t.node == "ev.no" && t.Note.Contains(MenuKit.Money(rookie.fee)), "no money: he says no, the narrator says why", t.Note);

            // ---- a thousand calls at random ----
            var bad = new List<string>(); var nodes = new HashSet<string>(); var asked = new HashSet<string>();
            int calls = 0, long1 = 0, long2 = 0; string l1 = "", l2 = "";
            for (int g = 0; g < 160 && bad.Count < 8; g++)
            {
                PtCareer(Random.value < 0.3f ? Random.Range(0, 150) : Random.Range(150, 9000));
                s = ptS;
                s.day = Random.Range(3, 200); s.slotIndex = Random.Range(0, LifeRules.SlotCount);
                s.streetRep = Random.Range(0, 100); s.racingRep = Random.Range(0, 100);
                foreach (var ev in Events.All)
                {
                    if (ev.street && Random.value < 0.8f) Events.Hear(s, ev, "test");
                    if (Random.value < 0.25f) s.evEntries.Add(new EventEntry { id = ev.id, edition = -5, closed = true, withdrawn = Random.value < 0.3f });
                }
                foreach (var ev in Events.All.OrderBy(x => Random.value).Take(7))
                {
                    calls++;
                    try
                    {
                        t = PvCall(ev);
                        if (t == null) { bad.Add(ev.id + " does not pick up"); continue; }
                        for (int step = 0; step < 10; step++)
                        {
                            nodes.Add(t.node);
                            var l = t.Answers();
                            string said = t.Said, note = t.Note ?? "";
                            if (l.Count == 0 || l.Count > PhoneTalk.MaxAnswers) bad.Add(ev.id + " " + t.node + " has " + l.Count + " answers");
                            if (said.Contains("{") || note.Contains("{") || said.Contains("  ") || said.Contains("..") || string.IsNullOrWhiteSpace(said)) bad.Add(ev.id + " " + t.node + " says " + said + " / " + note);
                            if (t.node == "ev.fee" && l[0].key != "ev.pay") bad.Add("SIGN ME UP is not first");
                            if (said.Length > long1) { long1 = said.Length; l1 = said; }
                            if (note.Length > long2) { long2 = note.Length; l2 = note; }
                            foreach (var a in l) if (PhoneTalk.Words(t, a).Contains("{") || PhoneTalk.Words(t, a).Length > 60) bad.Add(a.key + ": " + PhoneTalk.Words(t, a));
                            if (l.Count == 0) break;
                            var ch = l[Random.Range(0, l.Count)];
                            asked.Add(ch.key);
                            int had = s.money, fee = PhoneTalk.EventFee(t);
                            bool on = t.Choose(ch);
                            if (had - s.money != (ch.key == "ev.pay" ? fee : 0)) bad.Add(t.node + "/" + ch.key + " moved " + (had - s.money));
                            if (ch.key == "ev.pay" && Events.ActiveEntry(s, ev) == null) bad.Add(ev.id + " paid and not signed up");
                            if (s.money < 0) bad.Add("money below nothing");
                            if (!on) break;
                        }
                        if (Events.ActiveEntry(s, ev) == null) continue;
                        t = PvCall(ev);   // he calls again
                        nodes.Add(t.node);
                        if (t.node != "ev.in") bad.Add(ev.id + " does not know that he is on the list");
                    }
                    catch (System.Exception x) { bad.Add(ev.id + " threw " + x.GetType().Name + " " + x.Message + " " + (x.StackTrace ?? "").Split('\n')[0].Trim()); }
                }
            }
            Check(bad.Count == 0, calls + " calls about events at random", bad.Count == 0 ? "ok" : string.Join(" | ", bad.Take(6)));
            var never = PhoneTalk.Nodes.Select(x => x.id).Where(i => i.StartsWith("ev.") && !nodes.Contains(i)).ToList();
            Check(never.Count == 0, "every moment of them was reached", never.Count == 0 ? "all" : string.Join(" ", never));
            Line("    the longest line (" + long1 + "): " + l1);
            Line("    the longest note (" + long2 + "): " + l2);
            // the talk never says that somebody passed or failed
            var judged = PhoneTexts.Keys.SelectMany(k => PhoneTexts.All(k).Select(w => (k, w))).Where(x => System.Text.RegularExpressions.Regex.IsMatch(x.w, "\\b([Ff]ailed|[Pp]assed|[Ss]uccess)\\b")).Select(x => x.k).ToList();
            Check(judged.Count == 0, "no line says passed or failed", judged.Count == 0 ? "none" : string.Join(" ", judged));
        }
    }
}
