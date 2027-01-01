using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// ONE PART (the parts shop's third level, LifeHomeScreen.Parts.cs): on the
    /// left its picture and what it does and asks; on the right its stages in a
    /// chain, every number before and after, what it opens on the tuning page,
    /// the ways to get it, one big button that buys, and beside it the one that
    /// puts it on the work order (life151; LifeHomeScreen.WorkOrder.cs). Any
    /// stage can be had at once: the price and the days are those of every stage
    /// up to it.
    ///
    /// The ways are the game's own: DO IT YOURSELF (cheaper, needs the skill,
    /// the car stays home), LEAVE IT AT THE SHOP (no skill, they keep the car)
    /// and, when the very part is on it, OFF YOUR SHELF (free). A part fitted
    /// by a skill you have is certain: the fitting has no dice in it (repairs
    /// on the bench do), so the page says 100% or says the skill that is missing.
    /// </summary>
    public partial class LifeHomeScreen
    {
        /// <summary>One way of getting the part on the car.</summary>
        struct PartWay
        {
            public int how;
            public string icon, title, price, line1, line2, button, under;
            /// <summary>The button's words and the line under them on a narrow screen.</summary>
            public string brief, soon;
            /// <summary>Why it cannot be chosen now; null = it can.</summary>
            public string no;
            public UnityEngine.Events.UnityAction go;
        }

        void BuildPartLine()
        {
            var car = GarageCar;
            if (car == null) { tab = "garage"; Rebuild(); return; }
            var spec = CarCatalog.Get(car);
            var line = PartShop.Find(partLine);
            if (spec == null || line == null || !PartShop.Offered(spec, line)) { tab = "tune"; Rebuild(); return; }
            partGroup = line.group;
            spec = PartShop.SheetFor(spec, line);   // (a factory turbo's NA ladder and blower: the engine without it)

            int max = PartShop.MaxStage(line), fitted = PartShop.StageOf(car, spec, line);
            var pend = PartShop.PendingOf(S, car, spec, line);
            string shut = PartShop.PathRefusal(S, car, spec, line);
            int have = pend == null || line.choice ? fitted : Mathf.Max(fitted, line.IsLadder ? pend.upgradeStage : 1), picked = WorkOrder.Picked(car, line);
            int next = Mathf.Min(have + 1, max);
            int stage = partStage > 0 ? Mathf.Clamp(partStage, 1, max) : line.choice ? PsChoice(line, fitted, picked, pend) : picked > have ? picked : pend != null ? Mathf.Min(have, max) : next;

            string group = PartShop.GroupName(spec, line.group), title = PartShop.LineTitle(spec, line);
            float y = PsTitle(PartShop.LineIcon(line), title, group == line.name ? "PARTS  >" : "PARTS  >  " + group + "  >", car, true);
            float room = y - PsFloor, slack = Mathf.Max(0f, room - 386f);

            // ---- the left: the picture, and what the part does ----
            float lw = Mathf.Floor(ColW * 0.42f);
            float ph = Mathf.Min(lw / 1.6f, room - 172f);
            EvRound(body, "PartPicBack", ColL, y, lw, ph, PsDeep, 14f);
            var tex = PartShop.Pic(line, stage);
            if (tex != null) PsPicture(body, "PartPic", tex, ColL + 5f, y - 5f, lw - 10f, ph - 10f, Color.white, true);
            else PsIcon(body, PartShop.LineIcon(line), ColL + (lw - ph * 0.6f) * 0.5f, y - ph * 0.2f, ph * 0.6f, PsSlot);
            float ly = y - ph - 10f;
            // One block of text, the hint in it as the last line: where a word wraps depends on the screen, and two
            // blocks placed by a measured height lay over each other at 3840 x 2160 (seen 12-22).
            string about = Upgrades.PartWords(spec, PsComp(car, spec, line, stage)) ?? PartShop.About(spec, line, stage), aside = PsAside(car, spec, line, stage);
            string all = aside == "" ? about : about + "\n<color=#" + ColorUtility.ToHtmlStringRGB(MenuKit.Accent) + ">" + aside + "</color>";
            var told = MenuKit.Para(body, all, slack > 80f ? 22 : 20, new Vector2(0.5f, 1f), new Vector2(ColL + 4f, ly), out float toldH,
                TextAnchor.UpperLeft, Color.white, lw - 8f);
            told.supportRichText = true;
            if (aside != "" && ly - toldH - 24f < PsFloor) told.text = about;   // no room (one line to spare): it is a hint, not a rule
            told.gameObject.name = "PartAbout";

            // ---- the right: the chain, the numbers, the ways, the button ----
            float x = ColL + lw + 18f, w = ColR - x;
            float ry = y;
            bool blower = EpWithBlower(car, spec, line);
            if (line.IsLadder || blower || line.mod == Upgrades.Mod.LowPistons) ry = PsChain(line, blower, stage, car, spec, x, ry, w);

            bool own = line.choice ? stage == fitted : stage <= fitted;
            bool coming = line.choice ? pend != null && stage == pend.upgradeStage : stage > fitted && stage <= have, ordered = !coming && !own && (line.choice ? stage == picked : picked > have && stage <= picked);
            string held = own || coming || shut != null ? null : PartShop.StageRefusal(S, car, spec, line, stage);   // (too much compression for this turbo stage)
            string badge = own ? "INSTALLED" : coming ? "ON ITS WAY" : shut != null || held != null ? "CLOSED" : ordered ? "ON THE ORDER"
                         : !line.IsLadder || line.choice || stage > have + 1 ? "NOT INSTALLED" : "NEXT";
            Color badgeBg = badge == "INSTALLED" ? MenuKit.Accent : coming ? MenuKit.Good : badge == "CLOSED" ? PsSlot : Color.white;
            float bw = EvChipW(badge);
            EvLine(PartShop.StageName(spec, line, stage), 30, x, ry, w - bw - 12f, 36f, Color.white, TextAnchor.MiddleLeft, true, null, PsSq);
            EvChip(body, badge, x + w - bw, ry - 5f, badgeBg, badgeBg == PsSlot ? Color.white : PsInk, 27f);
            ry -= 40f;

            ry = PsNumbers(PartShop.Changes(S, car, spec, line, stage, stage > have ? have : -1), x, ry, w, 46f + Mathf.Min(16f, slack * 0.12f)) - 2f;
            string opens = PsOpens(car, spec, line, stage);
            if (opens != "" && line.mod.HasValue)
            {
                // An adjustable part changes nothing until it is set: what it opens is its whole point.
                EvRound(body, "NumBox", x, ry, w, 54f, EvCardBg, 8f);
                EvLine(own ? "OPEN ON THE TUNING PAGE" : "OPENS ON THE TUNING PAGE", 20, x + 10f, ry - 4f, w - 20f, 21f, MenuKit.Dim, TextAnchor.MiddleLeft, false, null, 0.84f);
                EvLine(opens, 24, x + 10f, ry - 24f, w - 20f, 26f, MenuKit.Accent, TextAnchor.MiddleLeft, true, null, PsSq);
                ry -= 62f;
            }
            else if (opens != "")
            {
                EvLine((own ? "OPEN ON THE TUNING PAGE:  " : "OPENS ON THE TUNING PAGE:  ") + opens, 20, x, ry, w, 24f, MenuKit.Accent,
                    TextAnchor.MiddleLeft, false, null, PsSq);
                ry -= 29f;
            }
            ry -= Mathf.Min(10f, slack * 0.08f);

            const float Bh = 62f;
            float btnTop = PsFloor + Bh;
            if (coming)
                PsPanel(x, ry, w, Mathf.Min(150f, ry - PsFloor), "clock", MenuKit.Good, PsJobLine(PartShop.JobFor(S, car, line, stage) ?? pend), pend.venue > CarWhere.VenueDiy
                    ? HomeMenu.On ? "They keep the car until then; you pick it up there." : "They keep the car until then." : "The car stays on your drive until it is ready.");
            else if (own) PsFittedPanel(car, spec, line, x, ry, w);
            else if (shut != null) PsShutPanel(car, spec, line, shut, x, ry, w);
            else if (held != null) PsHeldPanel(car, spec, x, ry, w);
            else PsWays(car, line, stage, picked, PsGetWays(car, spec, line, stage), x, ry, w, btnTop, Bh);
        }

        /// <summary>The seat to look at first: the one on the order, on its way, or in it; else the first.</summary>
        static int PsChoice(PartShop.Line line, int fitted, int picked, PendingPart pend) =>
            picked > 0 ? picked : pend != null ? Mathf.Clamp(pend.upgradeStage, 1, PartShop.MaxStage(line)) : Mathf.Max(1, fitted);

        /// <summary>
        /// What the compression makes of this part on this engine, said before he pays (life151, owner slide 9: "different types of
        /// builds with different desired compression ratios"): in place of the part's own text. Null = nothing to say.
        /// </summary>
        string PsComp(OwnedCar car, CarSpec spec, PartShop.Line line, int stage)
        {
            if (!spec.CanFitTurboKit) return null;
            int na = PartShop.HighComp(S, car);
            bool low = Upgrades.LowComp(S, car);
            string high = na >= 4 ? "very high" : "high";
            int Hp(int ps) => CarSpec.ToHp(ps);
            if (line.kit)
            {
                int full = Hp(spec.HpAtStage(Upgrades.MaxStage, true));
                if (na > 0 && stage == 1 && !low)
                    return "COMPRESSION: " + high + ". This engine was built to breathe by itself, so it takes little boost: a kit brings it to " + Hp(spec.CapHp(na)) + " hp and no further, with little lag. Low-compression pistons open the stages behind it, up to " + full + " hp.";
                if (na > 0 && stage == 1) return "COMPRESSION: low, with the new pistons. The kit goes on your NA build and brings it to " + Hp(spec.CapHp(na)) + " hp at once. The stages behind it are open, up to " + full + " hp.";
                int back = Upgrades.KitTradeIn(S, car, spec);
                if (back > 0 && stage == 1) return "COMPRESSION: normal, it takes the full boost. A turbo has its own intake, exhaust and cams: the ones you fitted come off and sell for " + MenuKit.Money(back) + ". An NA build or a blower needs the engine back to stock first.";
                return null;
            }
            int HpWith(int st, bool limit) { EnginePaths.Peak(spec, new CarTune.Stages { power = st, limit = limit }, true, false, out int hp, out _, out _); return hp; }
            if (line.mod == Upgrades.Mod.Supercharger && na > 0)
                return low ? "COMPRESSION: low, with the pistons that are in it. The belt-driven blower gives all it has: " + HpWith(na, false) + " hp. It pushes from idle, so there is no lag, and it whines."
                           : "COMPRESSION: " + high + ". This engine takes little boost: with the blower it stops at " + HpWith(na, true) + " hp. Low-compression pistons open the rest, " + HpWith(na, false) + " hp. It pushes from idle, so there is no lag, and it whines.";
            if (line.key == "engine_na" && car.supercharged && stage >= CarTune.HighComp)
                return low ? "COMPRESSION: low. Low-compression pistons are in it, so the blower gives all it has on this stage too: " + HpWith(stage, false) + " hp."
                           : "COMPRESSION: " + (stage >= 4 ? "very high" : "high") + " with this stage. Your blower may then give only a little: " + HpWith(stage, true) + " hp. With low-compression pistons it is " + HpWith(stage, false) + " hp.";
            if (line.mod == Upgrades.Mod.LowPistons && car.pistons == 2) return "They have been in this engine since the blower went on. They keep the compression low, so the blower gives all it has on every stage.";
            return null;
        }

        struct PartNode
        {
            /// <summary>0 = the blower, 1 to 4 = a stage or a seat, 5 = the pistons.</summary>
            public int id;
            public string txt;
            public bool own, coming, open, order, next;
        }

        /// <summary>The stages as a chain of buttons: fitted (amber, ticked), on its way (green), on the work order (amber outline), to be had
        /// (the next in amber), closed (a lock). Any can be looked at. With <paramref name="blower"/> the blower stands before them, as 0: the NA stages are the rest of its way, and
        /// either can be first. On an engine of high compression the pistons stand where they are needed: after the kit's first stage, or behind the NA stages under a blower.
        /// The seats are a row and no chain: any of them, in any order.</summary>
        float PsChain(PartShop.Line line, bool blower, int stage, OwnedCar car, CarSpec spec, float x, float y, float w)
        {
            const float H = 42f;
            var ladder = line.IsLadder ? line : PartShop.Find(!blower && line.mod == Upgrades.Mod.LowPistons ? "turbo_kit" : "engine_na");
            int fitted = PartShop.StageOf(car, spec, ladder), picked = WorkOrder.Picked(car, ladder);
            var pend = PartShop.PendingOf(S, car, spec, ladder);
            string shut = PartShop.PathRefusal(S, car, spec, ladder);
            int have = pend != null && !ladder.choice ? Mathf.Max(fitted, pend.upgradeStage) : fitted;
            var nodes = new List<PartNode>();
            for (int i = 1; i <= Upgrades.MaxStage; i++)
            {
                var n = new PartNode { id = i, own = ladder.choice ? i == fitted : i <= fitted };
                n.coming = !n.own && (ladder.choice ? pend != null && i == pend.upgradeStage : i <= have);
                n.open = !n.own && !n.coming && shut == null && PartShop.StageRefusal(S, car, spec, ladder, i) == null;
                n.order = n.open && (ladder.choice ? i == picked : i <= picked);
                n.next = n.open && (n.order || !ladder.choice && i == have + 1);
                nodes.Add(n);
            }
            if (blower)
            {
                var fan = PartShop.Find("supercharger");
                var n = new PartNode { id = 0, txt = "BLOWER", own = car.supercharged };
                n.coming = !n.own && Upgrades.ModJob(S, car, Upgrades.Mod.Supercharger) != null;
                n.open = !n.own && !n.coming && shut == null;
                n.order = n.open && WorkOrder.Picked(car, fan) > 0;
                n.next = n.open;
                nodes.Insert(0, n);
            }
            if ((blower || ladder.kit) && (car.pistons > 0 || PartShop.HighComp(S, car) > 0 && (blower || shut == null)))
            {
                var o = Upgrades.OfferFor(S, car, spec, Upgrades.Mod.LowPistons);
                var n = new PartNode { id = 5, txt = Upgrades.PartWords(spec, "PISTONS"), own = car.pistons > 0, coming = Upgrades.ModJob(S, car, Upgrades.Mod.LowPistons) != null };
                n.open = !n.own && !n.coming && o.available;
                n.order = n.open && WorkOrder.Picked(car, PartShop.Find("pistons")) > 0;
                n.next = n.order;
                nodes.Insert(ladder.kit ? 1 : nodes.Count, n);
            }

            int named = 0;
            foreach (var n in nodes) if (n.txt != null) named++;
            int count = nodes.Count, on = line.mod == Upgrades.Mod.Supercharger ? 0 : line.mod == Upgrades.Mod.LowPistons ? 5 : stage;
            float Link = named > 0 ? 14f : 18f, head = named > 0 ? Mathf.Clamp(w * 0.2f, 118f, 126f) : 0f;
            float cw = (w - 6f - head * named - Link * (count - 1)) / (count - named);
            bool words = cw >= 118f || named == 0;   // (a narrow screen has room for the number alone)
            y -= 3f;
            float cx = x + 3f;
            for (int k = 0; k + 1 < count && !ladder.choice; k++)
            {
                cx += nodes[k].txt != null ? head : cw;
                EvRound(body, "Link", cx - 3f, y - H * 0.5f + 3f, Link + 6f, 6f, nodes[k].own && nodes[k + 1].own ? MenuKit.Accent : PsSlot, 3f);
                cx += Link;
            }
            cx = x + 3f;
            foreach (var n in nodes)
            {
                float nw = n.txt != null ? head : cw;
                Color edge = n.own || n.next ? MenuKit.Accent : n.coming ? MenuKit.Good : PsSlot;
                Color fill = n.own ? MenuKit.Accent : n.id == on ? PsBoxLit : PsBox;
                Color ink = n.own ? PsInk : n.coming ? MenuKit.Good : n.next ? MenuKit.Accent : n.open ? Color.white : PsGrey;
                if (n.id == on) EvRound(body, "Chosen", cx - 3f, y + 3f, nw + 6f, H + 6f, Color.white, H * 0.5f + 3f);
                EvRound(body, "Edge", cx, y, nw, H, edge, H * 0.5f);
                float iw = nw - 5f, ih = H - 5f;
                int cap = n.id;
                var b = PsButton("stage" + n.id, cx + 2.5f, y - 2.5f, iw, ih, ih * 0.5f, fill, () =>
                {
                    partLine = cap == 0 ? "supercharger" : cap == 5 ? "pistons" : ladder.key;
                    if (blower && cap > 0) engineWay = EnginePaths.Path.Blower;   // (the blower stays before them)
                    partStage = cap == 5 ? 0 : cap; partHow = -1; partRevertArmed = false; Rebuild();
                });
                Transform p = b.transform;
                string ic = n.own ? "check" : n.coming ? "clock" : n.order ? "order" : n.open ? "" : "lock";
                float icw = ic == "" ? 0f : 23f;
                string txt = n.txt ?? (ladder.choice ? EvFit(iw - 16f - icw, 20, true, SeatShort[n.id], SeatShorter[n.id]) : words ? "STAGE " + n.id : n.id.ToString());
                float tw = Mathf.Min(EvTextW(txt, 20, true) * 0.84f + 4f, iw - 16f - icw), tx = -(tw + icw) * 0.5f;
                if (ic != "") PsIcon(p, ic, tx, -(ih - 18f) * 0.5f, 18f, ink);
                EvLine(txt, 20, tx + icw, 0f, tw, ih, ink, TextAnchor.MiddleLeft, true, p, 0.84f);
                cx += nw + Link;
            }
            return y - H - 7f;
        }

        /// <summary>The four seats in a word or two, for their buttons.</summary>
        static readonly string[] SeatShort = { "", "SPORT", "BUCKET", "RACE BUCKET", "FIXED-BACK" }, SeatShorter = { "", "SPORT", "BUCKET", "RACE", "FIXED" };

        /// <summary>The numbers, two across: what it is; before, an arrow, after; the difference.</summary>
        float PsNumbers(List<PartShop.Num> nums, float x, float y, float w, float h)
        {
            const float Gap = 6f;
            float cw = (w - Gap) * 0.5f;
            for (int i = 0; i < nums.Count; i++)
            {
                var n = nums[i];
                bool alone = i == nums.Count - 1 && i % 2 == 0;
                float bw = alone ? w : cw, bx = x + (i % 2) * (cw + Gap), by = y - (i / 2) * (h + Gap), pad = (h - 46f) * 0.5f;
                EvRound(body, "NumBox", bx, by, bw, h, EvCardBg, 8f);
                EvLine(n.label, 20, bx + 10f, by - pad - 1f, bw - 20f, 21f, MenuKit.Dim, TextAnchor.MiddleLeft, false, null, 0.84f);
                float ty = by - pad - 20f, tx = bx + 10f;
                Color after = n.same ? Color.white : n.good ? MenuKit.Good : MenuKit.Accent;
                string gain = n.same ? "SAME" : n.gain;
                float gw = gain == "" ? 0f : EvTextW(gain, 20, true) * 0.84f + 4f;
                if (n.from != "")
                {
                    float fw = EvTextW(n.from, 24, true) * PsSq + 4f;
                    EvLine(n.from, 24, tx, ty, fw, 25f, Color.white, TextAnchor.MiddleLeft, true, null, PsSq);
                    PsIcon(body, "arrow", tx + fw + 4f, ty - 4f, 17f, after);
                    tx += fw + 27f;
                }
                EvLine(n.to, 24, tx, ty, bx + bw - 10f - tx - gw - (gw > 0f ? 6f : 0f), 25f, after, TextAnchor.MiddleLeft, true, null, PsSq);
                if (gw > 0f) EvLine(gain, 20, bx + bw - 10f - gw, ty, gw, 25f, n.same ? MenuKit.Dim : after, TextAnchor.MiddleRight, true, null, 0.84f);
            }
            return y - ((nums.Count + 1) / 2) * (h + Gap);
        }

        /// <summary>What a stage opens on the tuning page, in that page's own names.</summary>
        static string PsOpens(OwnedCar car, CarSpec spec, PartShop.Line line, int stage)
        {
            var rows = line.mod.HasValue ? CarSetupGate.OpenedBy(car, spec, line.mod.Value) : CarSetupGate.OpenedBy(car, spec, line.kind, stage);
            var names = new List<string>();
            foreach (var p in rows)
            {
                string n = CarSetupTable.GearIndex(p) >= 0 ? "EVERY GEAR" : TuneRowName(p);
                if (!names.Contains(n)) names.Add(n);
            }
            // Both ends of one setting are one name: SPRINGS, not FRONT SPRINGS and REAR SPRINGS.
            for (int i = 0; i < names.Count; i++)
                if (names[i].StartsWith("FRONT ") && names.Contains("REAR " + names[i].Substring(6)))
                {
                    names[i] = names[i].Substring(6);
                    names.Remove("REAR " + names[i]);
                }
            return string.Join("  ·  ", names.ToArray());
        }

        /// <summary>A hint about the choice, not the stage: the ceilings of the two power paths, the tires' limit on the brakes.</summary>
        string PsAside(OwnedCar car, CarSpec spec, PartShop.Line line, int stage)
        {
            if (line.IsLadder ? line.kind == Upgrades.Kind.Power : line.mod == Upgrades.Mod.Supercharger)
            {
                int Full(EnginePaths.Path p) => EnginePaths.Full(spec, p, !Upgrades.LowComp(S, car));
                return spec.ThreeWays
                    ? "Fully built: " + Full(EnginePaths.Path.Natural) + " hp without boost, " + (spec.Ways > 2 ? Full(EnginePaths.Path.Blower) + " hp with a blower, " : "") + Full(EnginePaths.Path.Turbo) + " hp with a turbo."
                    : "Fully built: " + Full(spec.IsTurbo ? EnginePaths.Path.Turbo : EnginePaths.Path.Blower) + " hp.";
            }
            if (line.IsLadder && line.kind == Upgrades.Kind.Brakes)
                foreach (var n in PartShop.Changes(S, car, spec, line, stage))
                    if (n.label == "STOPS AT" && n.same) return "The tires are the limit now: better ones let these brakes stop harder.";
            if (line.mod == Upgrades.Mod.LimitedSlip && Upgrades.FactoryFitted(car, Upgrades.Mod.LimitedSlip))
                return "This car has a factory LSD. It works, but it cannot be set. This one can.";
            return "";
        }

        // ---------------- how to get it ----------------

        void PsWays(OwnedCar car, PartShop.Line line, int stage, int picked, List<PartWay> ways, float x, float y, float w, float btnTop, float bh)
        {
            bool call = partsCall != "";
            int pick = -1;
            for (int i = 0; i < ways.Count; i++) if (ways[i].how == partHow) pick = i;
            // The page's own pick: the first way that can be taken now (the shelf is free, your own hands are cheaper).
            for (int i = 0; i < ways.Count && pick < 0; i++) if (ways[i].no == null) pick = i;
            if (pick < 0) pick = 0;

            const float Gap = 10f;
            float room = y - btnTop - 10f, h = Mathf.Min(room, 132f), top = y - (room - h) * 0.5f;
            float cw = (w - 6f - Gap * (ways.Count - 1)) / ways.Count;
            for (int i = 0; i < ways.Count; i++)
            {
                var way = ways[i];
                bool on = i == pick, can = way.no == null;
                float cx = x + 3f + i * (cw + Gap);
                if (on) EvRound(body, "WayEdge", cx - 3f, top + 3f, cw + 6f, h + 6f, can ? MenuKit.Accent : PsGrey, 13f);
                int cap = way.how;
                string name = way.how == 0 ? "way_diy" : way.how == 1 ? "way_shop" : "way_shelf";
                var b = PsButton(name, cx, top, cw, h, 10f, on ? PsBoxLit : PsCard, () => { partHow = cap; Rebuild(); });
                Transform p = b.transform;
                float X(float fromLeft) => fromLeft - cw * 0.5f;
                float py = -(h - 98f) * 0.5f;
                PsIcon(p, way.icon, X(12f), py - 2f, 23f, on ? MenuKit.Accent : PsGrey);
                EvLine(way.title, 20, X(42f), py, cw - 50f, 27f, on ? Color.white : MenuKit.Dim, TextAnchor.MiddleLeft, true, p, 0.84f);
                EvLine(way.price, 28, X(12f), py - 26f, cw - 24f, 28f, can ? MenuKit.Good : PsGrey, TextAnchor.MiddleLeft, true, p, 0.9f);
                EvLine(way.no ?? way.line1, 20, X(12f), py - 54f, cw - 24f, 22f, can ? Color.white : MenuKit.Bad, TextAnchor.MiddleLeft, false, p, 0.84f);
                EvLine(way.line2, 20, X(12f), py - 76f, cw - 24f, 22f, MenuKit.Dim, TextAnchor.MiddleLeft, false, p, 0.84f);
            }
            var chosen = ways[pick];
            // Buy it alone, or put it with the others. With the shop on the line there is only the order: he tells them all of it at once.
            float ow = call ? w : Mathf.Floor(w * 0.42f), bw = w - ow - Gap;
            if (!call)
                PsBig(EvFit(bw - 48f, 28, true, chosen.button, chosen.brief), chosen.no ?? EvFit(bw - 48f, 20, false, chosen.under, chosen.soon), x, btnTop, bw, bh,
                    chosen.no == null ? chosen.go : null, true);
            bool on2 = picked == stage;
            int others = 0;
            foreach (var l in PartShop.AllLines) if (l != line && WorkOrder.Picked(car, l) > 0) others++;
            PsBig(on2 ? "TAKE IT OFF THE ORDER" : "ADD TO THE ORDER", on2 ? "It is on the work order." : picked > 0 ? "Instead of stage " + picked + "."
                    : others > 0 ? "With " + others + (others == 1 ? " other job." : " other jobs.") : EvFit(ow - 48f, 20, false, "Several jobs at once save time.", "Several at once save time."),
                call ? x : x + bw + Gap, btnTop, ow, bh, () =>
                {
                    string off = WorkOrder.Pick(car, line, on2 ? 0 : stage);
                    LifeSimManager.Save();
                    Rebuild();
                    if (off != null) Toast(off + " IS OFF THE ORDER: NOT BOTH ON ONE CAR");
                }, call && !on2, "toorder");
        }

        string PsShort(int price) => S.money >= price ? null : "YOU ARE " + MenuKit.Money(price - S.money) + " SHORT";

        string PsSkillNo(bool can, int need) => can ? null : "NEEDS SKILL " + need + ", YOURS " + Mathf.FloorToInt(S.mechSkill);

        static string PsUpper(string s) => s == null ? null : s.ToUpperInvariant();

        /// <summary>A price; nothing to pay is a word.</summary>
        static string PsMoney(int v) => v <= 0 ? "FREE" : MenuKit.Money(v);

        static string PsDays(int days) => days <= 0 ? "TODAY" : days == 1 ? "1 DAY" : days + " DAYS";

        /// <summary>The ways to get this stage, with every stage under it that is missing: off the shelf (the next stage only), by his own
        /// hands, at the shop. The order is a work order of one line, so its time is that rule's (<see cref="WorkOrder"/>).</summary>
        List<PartWay> PsGetWays(OwnedCar car, CarSpec spec, PartShop.Line line, int stage)
        {
            var ways = new List<PartWay>();
            var kind = line.kind;
            var given = CarCatalog.Get(car);
            var it = WorkOrder.For(S, car, given, line, stage);
            string name = PartShop.StageName(given, line, stage);
            if (it == null)
            {
                string why = line.mod.HasValue ? Upgrades.OfferFor(S, car, spec, line.mod.Value).blockedReason : null;
                ways.Add(new PartWay { how = 0, icon = "hands", title = "DO IT YOURSELF", price = "", line1 = "", line2 = "", no = why ?? "NOT FOR THIS CAR", button = "NOT NOW", brief = "NOT NOW", under = "", soon = "" });
                return ways;
            }
            var one = new List<WorkOrder.Item> { it };
            var own = WorkOrder.Of(S, car, given, one, false);
            var shop = WorkOrder.Of(S, car, given, one, true);
            string steps = it.to - it.from > 1 ? it.Stages + "  ·  " : "";

            // The very part, on your own shelf (v24): free. A used turbo belongs on the turbo line, and starts that path.
            bool nextUp = line.IsLadder && stage == PartShop.StageOf(car, given, line) + 1;
            bool usedJob = line.mod == Upgrades.Mod.TrackWheels || line.mod == Upgrades.Mod.CarbonPanels;
            if (usedJob) kind = Upgrades.Kind.Weight;
            var spare = (nextUp || usedJob) && PartShop.PendingOf(S, car, given, line) == null ? Spares.ForUpgrade(S, car, kind, usedJob ? line.mod : null) : null;
            if (spare != null && line.IsLadder && kind == Upgrades.Kind.Power && spec.CanFitTurboKit && !car.turbo && spare.IsTurbo != line.kit) spare = null;
            if (line.IsLadder && kind == Upgrades.Kind.Power && spec.TurboOff && !car.turboOff) spare = null;   // (a shelf part goes on the engine as it is: with its turbo)
            if (spare != null && partsCall == "")
            {
                var sp = Spares.Plan(S, car, spare, false, Spares.Use.Upgrade);
                var cap = spare;
                string days = PsDays(sp.days);
                ways.Add(new PartWay
                {
                    how = 2, icon = "shelf", title = "OFF YOUR SHELF", price = "FREE",
                    line1 = Junkyard.GradeWord(spare.grade).ToUpperInvariant() + ": " + Shown.Of(spare.label).ToUpperInvariant(),
                    line2 = days + "  ·  THE CAR STAYS HOME",
                    no = sp.ok ? null : PsUpper(sp.reason ?? "not now"),
                    button = "INSTALL THE SPARE", brief = "INSTALL THE SPARE", under = "No charge. Ready in " + days.ToLowerInvariant() + ".", soon = "No charge.",
                    go = () => PsOrdered(Spares.Fit(S, car, cap, false, Spares.Use.Upgrade), Shown.Of(cap.label) + " (spare) going on"),
                });
            }
            if (partsCall == "")
                ways.Add(new PartWay
                {
                    how = 0, icon = "hands", title = "DO IT YOURSELF", price = PsMoney(own.total),
                    line1 = it.skill <= 0 ? "ANYBODY CAN DO IT" : "SKILL " + it.skill + ", YOURS " + Mathf.FloorToInt(S.mechSkill) + ": 100% SURE",
                    line2 = own.days <= 0 ? "DONE THE SAME DAY" : steps + PsDays(own.days) + "  ·  THE CAR STAYS HOME",
                    no = PsUpper(own.no),
                    button = (own.total <= 0 ? "DO IT MYSELF   " : "BUY + INSTALL IT MYSELF   ") + PsMoney(own.total), brief = "DO IT MYSELF   " + PsMoney(own.total),
                    under = own.days <= 0 ? "Done the same day. You learn from the job." : "Ready in " + PsDays(own.days).ToLowerInvariant() + ". You learn from the job.",
                    soon = own.days <= 0 ? "Done the same day." : "Ready in " + PsDays(own.days).ToLowerInvariant() + ".",
                    go = () => PsOrdered(WorkOrder.Place(S, car, given, one, false), own.days <= 0 ? name.ToLowerInvariant() + " installed" : name + " ordered"),
                });
            ways.Add(new PartWay
            {
                how = 1, icon = "shop", title = partsCall != "" ? Places.ById(partsCall)?.name ?? "THE SHOP" : "LEAVE IT AT THE SHOP", price = MenuKit.Money(shop.total),
                line1 = (shop.parts <= 0 ? "LABOR " + MenuKit.Money(shop.labor) + ", NO PARTS" : "PARTS " + MenuKit.Money(shop.parts) + ", LABOR " + MenuKit.Money(shop.labor)) + (shop.tow > 0 ? ", TOW " + MenuKit.Money(shop.tow) : ""), line2 = steps + PsDays(shop.days) + "  ·  THEY KEEP THE CAR",
                no = PsUpper(shop.no),
                button = "BOOK THE SHOP   " + MenuKit.Money(shop.total), brief = "THE SHOP   " + MenuKit.Money(shop.total),
                under = (WorkOrder.ShopFor(S, car, partsCall != "" ? Places.ById(partsCall) : null)?.name ?? CarWhere.MechanicName) + " keeps the " + PhoneTalk.CarTold(S.cars, car) + " for " + PsDays(shop.days).ToLowerInvariant() + ".",
                soon = "Ready in " + PsDays(shop.days).ToLowerInvariant() + ".",
                go = BookIt(car, () => PsOrdered(WorkOrder.Place(S, car, given, one, true), name + " ordered")),
            });
            return ways;
        }

        void PsOrdered(string err, string ok)
        {
            partHow = -1;
            partStage = 0;   // the stage just paid for stays on screen, as "on its way"
            var line = PartShop.Find(partLine);
            if (err == null && line != null && line.IsLadder && GarageCar != null)
                focusAfterRebuild = "stage" + (line.choice ? PsChoice(line, PartShop.StageOf(GarageCar, CarCatalog.Get(GarageCar), line), 0, PartShop.PendingOf(S, GarageCar, CarCatalog.Get(GarageCar), line))
                                                           : Mathf.Clamp(WorkOrder.Have(S, GarageCar, CarCatalog.Get(GarageCar), line), 1, PartShop.MaxStage(line)));
            Booked(err, ok);
        }

        // ---------------- fitted, or shut ----------------

        /// <summary>The stage (or part) is on the car: say so; the ways on are the next stage, the tuning page, and the engine back to stock.</summary>
        void PsFittedPanel(OwnedCar car, CarSpec spec, PartShop.Line line, float x, float y, float w)
        {
            const float Bh = 58f, Gap = 10f;
            float btnTop = PsFloor + Bh;
            int fitted = PartShop.StageOf(car, spec, line);
            bool full = line.choice || fitted >= PartShop.MaxStage(line);
            var row = PsOpenRow(car, spec, line, fitted);
            PsPanel(x, y, w, Mathf.Min(150f, y - btnTop - 8f), "check", MenuKit.Good, line.IsLadder && full && !line.choice ? "FULLY BUILT" : line.choice ? "IN THE CAR" : "ON THE CAR",
                line.choice ? "Any other seat can go in: this one then sells for half." : line.mod == Upgrades.Mod.LowPistons ? "The engine takes all the boost a turbo or a blower gives." : row.HasValue ? "Its settings are open on the tuning page." : "It works as it is: there is nothing to set.");
            bool engine = (line.IsLadder ? line.kind == Upgrades.Kind.Power : line.mod == Upgrades.Mod.Supercharger || line.mod == Upgrades.Mod.LowPistons) && Upgrades.RevertRefuses(S, car, spec) == null;
            int n = (full ? 0 : 1) + (row.HasValue ? 1 : 0) + (engine ? 1 : 0);
            if (n == 0) return;
            float cw = (w - Gap * (n - 1)) / n, bx = x;
            if (!full)
            {
                PsBig("NEXT STAGE", "", bx, btnTop, cw, Bh, () => { partStage = 0; focusAfterRebuild = "stage" + (fitted + 1); Rebuild(); }, false, "gostage");
                bx += cw + Gap;
            }
            if (row.HasValue)
            {
                PsBig("SET IT UP", "", bx, btnTop, cw, Bh, () => OpenTuning(car, spec, row), true, "setitup");
                bx += cw + Gap;
            }
            if (engine) PsRevert(car, spec, bx, btnTop, cw, Bh);
        }

        /// <summary>The first setting this part has opened on the tuning page, if any.</summary>
        static SetupParam? PsOpenRow(OwnedCar car, CarSpec spec, PartShop.Line line, int fitted)
        {
            if (line.mod.HasValue) { foreach (var p in CarSetupGate.OpenedBy(car, spec, line.mod.Value)) return p; return null; }
            for (int st = 1; st <= fitted; st++) foreach (var p in CarSetupGate.OpenedBy(car, spec, line.kind, st)) return p;
            return null;
        }

        /// <summary>The engine is on the other power path: what to do about it.</summary>
        void PsShutPanel(OwnedCar car, CarSpec spec, PartShop.Line line, string shut, float x, float y, float w)
        {
            const float Bh = 58f;
            float btnTop = PsFloor + Bh;
            if (line.choice)
            {
                PsPanel(x, y, w, Mathf.Min(150f, y - btnTop - 8f), "clock", MenuKit.Accent, shut, "Another seat can be ordered when that one is in.");
                return;
            }
            bool can = Upgrades.RevertRefuses(S, car, spec) == null;
            PsPanel(x, y, w, Mathf.Min(150f, y - btnTop - 8f), "lock", MenuKit.Accent, shut,
                can ? "One engine, one path. Back to stock opens both." : "One engine, one path. Wait until the job is done.");
            if (can) PsRevert(car, spec, x, btnTop, w, Bh);
        }

        /// <summary>This turbo stage gives more boost than the engine's compression takes: what opens it, and the way there.</summary>
        void PsHeldPanel(OwnedCar car, CarSpec spec, float x, float y, float w)
        {
            const float Bh = 58f;
            float btnTop = PsFloor + Bh;
            PsPanel(x, y, w, Mathf.Min(150f, y - btnTop - 8f), "lock", MenuKit.Accent, EvFit(w - 110f, 26, true, Upgrades.CompHigh, "TOO MUCH COMPRESSION"),
                "The kit stops at " + CarSpec.ToHp(spec.CapHp(PartShop.HighComp(S, car))) + " hp. " + Upgrades.PartWords(spec, "Other pistons open the rest."));
            var o = Upgrades.OfferFor(S, car, spec, Upgrades.Mod.LowPistons);
            PsBig(Upgrades.PartWords(spec, "LOW-COMPRESSION PISTONS   ") + MenuKit.Money(o.price), o.available ? "" : PsUpper(o.blockedReason), x, btnTop, w, Bh,
                () => { partLine = "pistons"; partStage = 0; partHow = -1; focusAfterRebuild = "stage5"; Rebuild(); }, true, "topistons");
        }

        /// <summary>ENGINE BACK TO STOCK: the first press asks, the second does it (the parts sell for half).</summary>
        void PsRevert(OwnedCar car, CarSpec spec, float x, float top, float w, float h)
        {
            string back = "+" + MenuKit.Money(Upgrades.RevertRefund(S, car, spec));
            var b = PsButton("REVERT", x, top, w, h, h * 0.5f, partRevertArmed ? new Color(0.55f, 0.14f, 0.12f, 1f) : EvPill, () =>
            {
                if (!partRevertArmed) { partRevertArmed = true; focusAfterRebuild = "REVERT"; Rebuild(); return; }
                partRevertArmed = false;
                partStage = 0;
                string err = Upgrades.RevertEngine(S, car, spec, out int got);
                Booked(err, "ENGINE BACK TO STOCK (+" + MenuKit.Money(got) + ")");
            });
            Transform p = b.transform;
            EvLine(partRevertArmed ? "PRESS AGAIN: ALL OF IT OFF" : "ENGINE BACK TO STOCK", 22, 16f - w * 0.5f, -3f, w - 32f, 28f, Color.white,
                TextAnchor.MiddleCenter, true, p, 0.84f);
            EvLine("the parts sell for half: " + back, 20, 16f - w * 0.5f, -29f, w - 32f, 24f, MenuKit.Good, TextAnchor.MiddleCenter, false, p, 0.84f);
        }
    }
}
