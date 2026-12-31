using System;
using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// A COLOR ON THE PHONE (life152; owner, 2026-12-31, slide 6: "I should be able to choose paint color when calling about car there").
    /// ANOTHER COLOR stands in every talk with a paint shop about a car it could spray. It leads to the paint page's own colors and
    /// sliders with the shop on the line (LifeHomeScreen.WorkCar.cs), and what was picked there comes back here as the matter
    /// <see cref="AboutColor"/>, "car|color": written down for a car that stands there, or, for one at home, sent for in the same call.
    /// The prices are the shop's own (BodyShop.PaintPrice), whatever the color, as at the counter.
    /// </summary>
    public static partial class PhoneTalk
    {
        public const string AboutColor = "color";
        /// <summary>He came back without one.</summary>
        public const int NoColor = -2;

        static string PickColor(Talk t, OwnedCar car) { t.car = car; t.door = "color"; return t.node; }

        /// <summary>The car this call is about.</summary>
        static TalkAnswer ColorAnswer => new TalkAnswer
        {
            key = "paint.color", live = true, spare = 1, when = CanPaint, words = t => Fill(t, PhoneTexts.Get(t.place, t.Case != null && t.Case.colorAsked ? "ask.paint.color.again" : "ask.paint.color", 0)),
            go = t => PickColor(t, t.car),
        };

        /// <summary>Nothing of his is there: one of the cars at home.</summary>
        static TalkAnswer ColorHello => new TalkAnswer
        {
            key = "paint.color", live = true, when = t => ShopTalk.On && Booth(t) == null && ColorCars(t).Count > 0,
            go = t => { var l = ColorCars(t); return l.Count == 1 ? PickColor(t, l[0]) : "color.which"; },
        };

        static List<OwnedCar> ColorCars(Talk t)
        {
            var l = AtHome(t.s);
            l.RemoveAll(x => !BodyShop.CanPaint(x));
            return l;
        }

        static int ColorPick(Talk t) => t.color >= 0 ? t.color : t.Case != null ? t.Case.paintPick : -1;

        static string ColorName(Talk t)
        {
            var def = t.car != null ? Paint.DefFor(CarCatalog.Get(t.car)) : null;
            if (def == null) return "the color it is";
            int p = ColorPick(t);
            return Paint.LabelOf(def, p >= 0 ? p : Paint.SkinFor(t.car)).ToLowerInvariant();
        }

        /// <summary>"The paint is the color it wears now", or the one he picked.</summary>
        static string ColorNote(Talk t) => t.Case != null && t.Case.colorAsked ? "note.paint.picked" : "note.paint.color";

        static string PaintOnlyWords(Talk t) =>
            Fill(t, PhoneTexts.Get(t.place, t.Case != null && t.Case.colorAsked ? "ask.paint.only.color" : "ask.paint.only", t.Turn));

        static void Written(Talk t, int pick)
        {
            var c = t.Case;
            if (c == null) return;
            c.paintPick = pick == Paint.SkinFor(t.car) ? -1 : pick;
            c.colorAsked = true;
            if (c.state == ShopTalk.Estimate) { BodyShop.AddColor(t.s, t.car, c); c.leftOut.Remove(BodyShop.PaintCode); }
        }

        static void BuildColor(Action<TalkNode> N)
        {
            About(AboutColor, id => BodyShop.Shop.id, t =>
            {
                string[] w = (t.call.id ?? "").Split('|');
                t.car = w.Length > 1 ? t.s.FindCar(w[0]) : null;
                if (t.car == null || !int.TryParse(w[1], out int pick)) return null;
                var c = t.Case;
                bool there = CarWhere.StandPlace(t.s, t.car) == t.place;
                if (there && c == null) { ShopTalk.Arrived(t.s, t.car); c = t.Case; }
                if (pick == NoColor) return there ? StartNode(t) : c != null && c.state == ShopTalk.Expected ? "shop.expected" : "paint.hello";
                if (!there && (c == null || c.state != ShopTalk.Expected)) { t.color = pick; return "color.home"; }
                Written(t, pick);
                t.say = "paint.color.noted";
                return !there ? "shop.expected" : c.state == ShopTalk.Here ? "color.here" : StartNode(t);
            });
            var never = new TalkAnswer { key = "never", go = t => null };
            N(new TalkNode
            {
                id = "color.which", line = t => "shop.which",
                more = t =>
                {
                    var l = new List<TalkAnswer>();
                    foreach (var x in ColorCars(t))
                    {
                        if (l.Count >= MaxAnswers - 1) break;
                        var car = x;
                        l.Add(new TalkAnswer { key = "car", words = tt => CarToldFirst(tt.s.cars, car), go = tt => PickColor(tt, car), under = tt => MenuKit.Money(BodyShop.PaintPrice(tt.s, car)) });
                    }
                    return l;
                },
                answers = new[] { never },
            });
            N(new TalkNode
            {
                id = "color.here", line = t => "paint.color.ok",
                answers = new[]
                {
                    new TalkAnswer { key = "paint.only", when = CanPaint, words = PaintOnlyWords, go = t => PaintOnly(t, false), under = t => MenuKit.Money(BodyShop.PaintPrice(t.s, t.car)) },
                    new TalkAnswer { key = "look", go = BodyLook },
                    ColorAnswer,
                    new TalkAnswer { key = "later", go = t => null },
                },
            });
            N(new TalkNode
            {
                id = "color.home", line = t => "paint.color.home",
                answers = new[]
                {
                    new TalkAnswer
                    {
                        key = "paint.send", when = t => HomeCalls.TowRefusal(t.s, t.car, t.place.id) == null,
                        under = t => HomeCalls.TowName + " " + MenuKit.Money(HomeCalls.TowFee) + "  ·  PAINT " + MenuKit.Money(BodyShop.PaintPrice(t.s, t.car)),
                        go = t =>
                        {
                            int pick = t.color;
                            if (HomeCalls.Tow(t.s, t.car, t.place.id) != null) return t.node;
                            Written(t, pick);
                            return PaintOnly(t, false);
                        },
                    },
                    new TalkAnswer
                    {
                        key = "drive", when = t => LifeRules.DriveRefusal(t.s, t.car) == null,
                        go = t => { ShopTalk.Expect(t.s, t.car, t.place, "", false); Written(t, t.color); t.say = "shop.expect.drive"; return "shop.bye"; },
                    },
                    new TalkAnswer { key = "paint.color.again", go = t => PickColor(t, t.car) },
                    never,
                },
            });
        }
    }
}
