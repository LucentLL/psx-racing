using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    public static partial class LifeSimSelfTest
    {
        /// <summary>AN ORDER ON TONY'S LINE (PC145): houses, businesses, a club, somebody without a name; the order is never changed by the talk.</summary>
        static void PmOrders()
        {
            var bad = new List<string>(); var nodes = new HashSet<string>(); var asked = new HashSet<string>(); var tags = new HashSet<string>();
            int calls = 0, longest = 0; string longSaid = "";
            Talk Ring(PizzaRun.Order o) => PhoneTalk.Open(ptS, new PhoneCall { place = PhoneTalk.BossId, matter = PhoneTalk.AboutOrder, id = o.number.ToString(), theyRang = true });
            try
            {
                for (int g = 0; g < 400 && bad.Count < 8; g++)
                {
                    PtCareer(Random.Range(0, 5000));
                    var s = ptS;
                    s.day = Random.Range(3, 200);
                    if (s.relations == null) s.relations = new RelationsState();
                    s.relations.goodRun = Random.value < 0.5f ? 0 : Random.Range(PhoneTalk.BossRun, 40);
                    s.streetRep = Random.Range(0, 100);
                    PizzaRun.Orders.Clear();
                    var shops = Relations.Businesses(s);
                    foreach (var p in shops) Relations.Knock(s, p.id, Random.Range(-60, 60));
                    int kind = g % 4;
                    var shop = shops[Random.Range(0, shops.Count)];
                    if (kind == 1 && Random.value < 0.5f)
                    {
                        shop = Places.ById("mechanic");
                        var c = ShopTalk.StartLook(s, ptCar, shop, false);
                        ptCar.standAt = shop.id;
                        if (Random.value < 0.6f) ShopTalk.Look(s, c);
                    }
                    var o = new PizzaRun.Order
                    {
                        number = Random.Range(1, 9), toppings = new int[Random.Range(1, 4)], bottles = Random.Range(0, 3), pay = Random.Range(6, 40), par = Random.Range(40f, 400f), house = 1,
                        address = kind == 1 && Random.value < 0.4f ? "" : "214 DOGWOOD LN",
                        place = kind == 1 ? shop.id : kind == 3 ? Relations.NightShiftId : "", special = kind == 3, club = kind == 2 ? Clubs.All[Random.Range(0, Clubs.All.Count())].id : "",
                    };
                    o.name = kind == 1 ? shop.name : o.address;
                    PizzaRun.Orders.Add(o);
                    int money = s.money, pay = o.pay;
                    var t = Ring(o);
                    calls++;
                    if (t == null || t.node != "order.hello" || t.machine) { bad.Add("kind " + kind + " does not talk"); continue; }
                    if (kind == 3 && t.Said.ToUpperInvariant().Contains(Places.ById(Relations.NightShiftId).name)) bad.Add("a special delivery gives its name");
                    if ((kind == 1) != (t.who == null)) bad.Add("who: " + (t.who ?? "the place") + " for kind " + kind);
                    for (int step = 0; step < 9; step++)
                    {
                        nodes.Add(t.node);
                        var l = t.Answers();
                        string said = t.Said, note = t.Note ?? "";
                        if (l.Count == 0 || l.Count > PhoneTalk.MaxAnswers) bad.Add(t.node + " has " + l.Count + " answers");
                        if (t.node == "order.hello" && l[0].key != "order.ok") bad.Add("YOU GOT IT is not first");
                        if ((said + note).Contains("{") || said.Contains("  ") || said.Contains("..") || said.Contains("Co. H") || string.IsNullOrWhiteSpace(said)) bad.Add(t.node + " says " + said + " / " + note);
                        if (said.Length > longest) { longest = said.Length; longSaid = said; }
                        foreach (var x in l) if (x.tag != null) tags.Add(x.tag + " " + x.key);
                        var a = l[Random.Range(0, l.Count)];
                        string words = PhoneTalk.Words(t, a);
                        if (words.Contains("{") || string.IsNullOrWhiteSpace(words)) bad.Add(a.key + ": " + words);
                        asked.Add(a.key);
                        if (!t.Choose(a)) { if (t.call.result != "taken" || !o.byPhone) bad.Add("the end without taking it"); break; }
                        if (step == 8) bad.Add("the talk does not end");
                    }
                    if (s.money != money || o.pay != pay || o.state != PizzaRun.OrderState.Up) bad.Add("the talk changed the order or the money");
                }
                Check(bad.Count == 0, calls + " orders by phone: said whole, YOU GOT IT first, the order as it was", bad.Count == 0 ? "ok" : string.Join(" | ", bad.Take(6)));
                var never = PhoneTalk.Nodes.Where(x => x.id.StartsWith("order.")).SelectMany(x => x.answers).Select(a => a.key).Where(k => !asked.Contains(k)).ToList();
                Check(never.Count == 0, "every answer came up and was said", never.Count == 0 ? string.Join(", ", tags) : string.Join(" ", never));
                Line("    the longest order (" + longest + "): " + longSaid);
                PizzaRun.Orders.Clear();
                var gone = PhoneTalk.Open(ptS, new PhoneCall { place = PhoneTalk.BossId, matter = PhoneTalk.AboutOrder, id = "3", theyRang = true });
                Check(gone != null && gone.node.StartsWith("boss."), "an order that went out meanwhile: it is Tony himself", gone?.node);
            }
            finally { PizzaRun.Orders.Clear(); }
        }
    }
}
