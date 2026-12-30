using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// ONE PART (the parts shop's third level, LifeHomeScreen.Parts.cs): on the
    /// left its picture and what it does and asks; on the right its stages in a
    /// chain, every number before and after, what it opens on the tuning page,
    /// the ways to get it, and one big button that buys.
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
            int next = Mathf.Min(fitted + 1, max);
            int stage = partStage <= 0 ? next : Mathf.Clamp(partStage, 1, max);

            string group = PartShop.GroupName(spec, line.group), title = PartShop.LineTitle(spec, line);
            float y = PsTitle(PartShop.LineIcon(line), title, group == line.name ? "PARTS  >" : "PARTS  >  " + group + "  >", car);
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
            string about = PartShop.About(spec, line, stage), aside = PsAside(car, spec, line, stage);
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
            if (line.IsLadder || blower) ry = PsChain(line, blower, line.IsLadder ? stage : 0, car, spec, pend, shut, x, ry, w);

            bool coming = pend != null && pend.upgradeStage == stage;
            string badge = stage <= fitted ? "INSTALLED" : coming ? "ON ITS WAY" : shut != null ? "CLOSED"
                         : !line.IsLadder ? "NOT INSTALLED" : stage == fitted + 1 ? "NEXT" : "LOCKED";
            Color badgeBg = badge == "INSTALLED" ? MenuKit.Accent : coming ? MenuKit.Good : badge == "NEXT" || badge == "NOT INSTALLED" ? Color.white : PsSlot;
            float bw = EvChipW(badge);
            EvLine(PartShop.StageName(spec, line, stage), 30, x, ry, w - bw - 12f, 36f, Color.white, TextAnchor.MiddleLeft, true, null, PsSq);
            EvChip(body, badge, x + w - bw, ry - 5f, badgeBg, badgeBg == PsSlot ? Color.white : PsInk, 27f);
            ry -= 40f;

            ry = PsNumbers(PartShop.Changes(S, car, spec, line, stage), x, ry, w, 46f + Mathf.Min(16f, slack * 0.12f)) - 2f;
            string opens = PsOpens(car, spec, line, stage);
            if (opens != "" && line.mod.HasValue)
            {
                // An adjustable part changes nothing until it is set: what it opens is its whole point.
                EvRound(body, "NumBox", x, ry, w, 54f, EvCardBg, 8f);
                EvLine(stage <= fitted ? "OPEN ON THE TUNING PAGE" : "OPENS ON THE TUNING PAGE", 20, x + 10f, ry - 4f, w - 20f, 21f, MenuKit.Dim, TextAnchor.MiddleLeft, false, null, 0.84f);
                EvLine(opens, 24, x + 10f, ry - 24f, w - 20f, 26f, MenuKit.Accent, TextAnchor.MiddleLeft, true, null, PsSq);
                ry -= 62f;
            }
            else if (opens != "")
            {
                EvLine((stage <= fitted ? "OPEN ON THE TUNING PAGE:  " : "OPENS ON THE TUNING PAGE:  ") + opens, 20, x, ry, w, 24f, MenuKit.Accent,
                    TextAnchor.MiddleLeft, false, null, PsSq);
                ry -= 29f;
            }
            ry -= Mathf.Min(10f, slack * 0.08f);

            const float Bh = 62f;
            float btnTop = PsFloor + Bh;
            if (coming)
                PsPanel(x, ry, w, Mathf.Min(150f, ry - PsFloor), "clock", MenuKit.Good, PsJobLine(pend), pend.venue > CarWhere.VenueDiy
                    ? HomeMenu.On ? "They keep the car until then; you pick it up there." : "They keep the car until then." : "The car stays on your drive until it is ready.");
            else if (stage <= fitted) PsFittedPanel(car, spec, line, x, ry, w);
            else if (shut != null) PsShutPanel(car, spec, shut, x, ry, w);
            else if (pend != null || stage > fitted + 1)
            {
                PsPanel(x, ry, w, ry - btnTop - 8f, "lock", PsGrey, pend != null ? PsJobLine(pend) : "INSTALL STAGE " + (stage - 1) + " FIRST",
                    "One stage at a time: each is built on the one before it.");
                int go = pend != null ? pend.upgradeStage : next;
                PsBig("GO TO STAGE " + go, "", x, btnTop, w, Bh, () => { partStage = go; focusAfterRebuild = "stage" + go; Rebuild(); }, false, "gostage");
            }
            else PsWays(line.IsLadder ? PsLadderWays(car, spec, line) : PsModWays(car, spec, line), x, ry, w, btnTop, Bh);
        }

        /// <summary>The stages as a chain of buttons: fitted (amber, ticked), on its way (green), the next (amber outline), locked. Any can be
        /// looked at. With <paramref name="blower"/> the blower stands before them, as 0: the NA stages are the rest of its way, and
        /// either can be first.</summary>
        float PsChain(PartShop.Line line, bool blower, int stage, OwnedCar car, CarSpec spec, PendingPart pend, string shut, float x, float y, float w)
        {
            int n = Upgrades.MaxStage, first = blower ? 0 : 1;
            int fitted = PartShop.StageOf(car, spec, line.IsLadder ? line : PartShop.Find("engine_na"));
            if (!line.IsLadder) pend = PartShop.PendingOf(S, car, spec, PartShop.Find("engine_na"));
            const float H = 42f;
            float Link = blower ? 14f : 18f;
            y -= 3f;
            float head = blower ? Mathf.Clamp(w * 0.2f, 118f, 126f) + Link : 0f, cw = (w - 6f - head - Link * (n - 1)) / n;
            bool words = cw >= 118f || !blower;   // (a narrow screen has room for the number alone)
            for (int i = first; i < n; i++)
                EvRound(body, "Link", x + 3f + head + i * (cw + Link) - Link - 3f, y - H * 0.5f + 3f, Link + 6f, 6f,
                    i == 0 ? car.supercharged && fitted > 0 ? MenuKit.Accent : PsSlot : i < fitted ? MenuKit.Accent : PsSlot, 3f);
            for (int i = first; i <= n; i++)
            {
                float cx = i == 0 ? x + 3f : x + 3f + head + (i - 1) * (cw + Link), nw = i == 0 ? head - Link : cw;
                bool own = i == 0 ? car.supercharged : i <= fitted, on = i == stage;
                bool coming = i > 0 && pend != null && pend.upgradeStage == i;
                bool nxt = !own && !coming && shut == null && (i == 0 || pend == null && i == fitted + 1);
                Color edge = own || nxt ? MenuKit.Accent : coming ? MenuKit.Good : PsSlot;
                Color fill = own ? MenuKit.Accent : on ? PsBoxLit : PsBox;
                Color ink = own ? PsInk : coming ? MenuKit.Good : nxt ? MenuKit.Accent : PsGrey;
                if (on) EvRound(body, "Chosen", cx - 3f, y + 3f, nw + 6f, H + 6f, Color.white, H * 0.5f + 3f);
                EvRound(body, "Edge", cx, y, nw, H, edge, H * 0.5f);
                float iw = nw - 5f, ih = H - 5f;
                int cap = i;
                var b = PsButton("stage" + i, cx + 2.5f, y - 2.5f, iw, ih, ih * 0.5f, fill, () =>
                {
                    if (blower) partLine = cap == 0 ? "supercharger" : "engine_na";
                    if (blower && cap > 0) engineWay = EnginePaths.Path.Blower;   // (the blower stays before them)
                    partStage = cap; partHow = -1; partRevertArmed = false; Rebuild();
                });
                Transform p = b.transform;
                string ic = own ? "check" : coming ? "clock" : nxt ? "" : "lock", txt = i == 0 ? "BLOWER" : words ? "STAGE " + i : i.ToString();
                float icw = ic == "" ? 0f : 23f, tw = Mathf.Min(EvTextW(txt, 20, true) * 0.84f + 4f, iw - 16f - icw);
                float tx = -(tw + icw) * 0.5f;
                if (ic != "") PsIcon(p, ic, tx, -(ih - 18f) * 0.5f, 18f, ink);
                EvLine(txt, 20, tx + icw, 0f, tw, ih, ink, TextAnchor.MiddleLeft, true, p, 0.84f);
            }
            return y - H - 7f;
        }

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
                int Full(EnginePaths.Path p) => EnginePaths.Full(spec, p);
                return spec.ThreeWays
                    ? "Fully built: " + Full(EnginePaths.Path.Natural) + " hp without boost, " + Full(EnginePaths.Path.Blower) + " hp with a blower, " + Full(EnginePaths.Path.Turbo) + " hp with a turbo."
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

        void PsWays(List<PartWay> ways, float x, float y, float w, float btnTop, float bh)
        {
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
            PsBig(chosen.button, chosen.no ?? chosen.under, x, btnTop, w, bh, chosen.no == null ? chosen.go : null, true);
        }

        string PsShort(int price) => S.money >= price ? null : "YOU ARE " + MenuKit.Money(price - S.money) + " SHORT";

        string PsSkillNo(bool can, int need) => can ? null : "NEEDS SKILL " + need + ", YOURS " + Mathf.FloorToInt(S.mechSkill);

        static string PsUpper(string s) => s == null ? null : s.ToUpperInvariant();

        static string PsDays(int days) => days <= 0 ? "TODAY" : days == 1 ? "1 DAY" : days + " DAYS";

        List<PartWay> PsLadderWays(OwnedCar car, CarSpec spec, PartShop.Line line)
        {
            var ways = new List<PartWay>();
            var kind = line.kind;
            // The order the shop would take: the car's next stage on its path, or the kit that starts the turbo path.
            bool startKit = line.kit && !car.turbo;
            var plan = startKit ? Upgrades.TurboKitPlan(S, car, spec) : Upgrades.NextStagePlan(S, car, spec, kind);
            string noWheels = kind == Upgrades.Kind.Tires && car.noWheels ? "NO WHEELS ON THE CAR" : null;
            string days = PsDays(plan.days);

            // The very part, on your own shelf (v24): free. A used turbo belongs on the turbo line, and starts that path.
            var spare = Spares.ForUpgrade(S, car, kind);
            if (spare != null && kind == Upgrades.Kind.Power && spec.CanFitTurboKit && !car.turbo && spare.IsTurbo != line.kit) spare = null;
            if (kind == Upgrades.Kind.Power && spec.TurboOff && !car.turboOff) spare = null;   // (a shelf part goes on the engine as it is: with its turbo)
            if (spare != null)
            {
                var sp = Spares.Plan(S, car, spare, false, Spares.Use.Upgrade);
                var cap = spare;
                ways.Add(new PartWay
                {
                    how = 2, icon = "shelf", title = "OFF YOUR SHELF", price = "FREE",
                    line1 = Junkyard.GradeWord(spare.grade).ToUpperInvariant() + ": " + Shown.Of(spare.label).ToUpperInvariant(),
                    line2 = days + "  ·  THE CAR STAYS HOME",
                    no = sp.ok ? null : PsUpper(sp.reason ?? "not now"),
                    button = "INSTALL THE SPARE", under = "No charge. Ready in " + days.ToLowerInvariant() + ".",
                    go = () => PsOrdered(Spares.Fit(S, car, cap, false, Spares.Use.Upgrade), Shown.Of(cap.label) + " (spare) going on"),
                });
            }
            ways.Add(new PartWay
            {
                how = 0, icon = "hands", title = "DO IT YOURSELF", price = MenuKit.Money(plan.diyPrice),
                line1 = "SKILL " + plan.skillReq + ", YOURS " + Mathf.FloorToInt(S.mechSkill) + ": 100% SURE",
                line2 = days + "  ·  THE CAR STAYS HOME",
                no = noWheels ?? PsSkillNo(plan.canDiy, plan.skillReq) ??
                     PsUpper(CarWhere.RefuseWork(S, car, CarWhere.VenueDiy, counter: false)) ?? PsShort(plan.diyPrice),
                button = "BUY + INSTALL IT MYSELF   " + MenuKit.Money(plan.diyPrice),
                under = "Ready in " + days.ToLowerInvariant() + ". You learn from the job.",
                go = () => PsOrdered(Upgrades.Order(S, car, spec, kind, false, turboKit: startKit), plan.stageName + " ordered"),
            });
            ways.Add(new PartWay
            {
                how = 1, icon = "shop", title = "LEAVE IT AT THE SHOP", price = MenuKit.Money(plan.shopPrice),
                line1 = "NO SKILL NEEDED: 100% SURE", line2 = days + "  ·  THEY KEEP THE CAR",
                no = noWheels ?? PsUpper(CarWhere.RefuseWork(S, car, CarWhere.VenueMechanic, counter: false)) ?? PsShort(plan.shopPrice),
                button = "BOOK THE SHOP   " + MenuKit.Money(plan.shopPrice),
                under = CarWhere.MechanicName + " keeps the car for " + days.ToLowerInvariant() + (HomeMenu.On ? "; you pick it up there." : "."),
                go = BookIt(car, () => PsOrdered(Upgrades.Order(S, car, spec, kind, true, turboKit: startKit), plan.stageName + " ordered")),
            });
            return ways;
        }

        void PsOrdered(string err, string ok)
        {
            partHow = -1;
            partStage = 0;   // the stage just paid for stays on screen, as "on its way"
            var line = PartShop.Find(partLine);
            if (err == null && line != null && line.IsLadder && GarageCar != null)
                focusAfterRebuild = "stage" + Mathf.Min(PartShop.StageOf(GarageCar, CarCatalog.Get(GarageCar), line) + 1, PartShop.MaxStage(line));
            Booked(err, ok);
        }

        List<PartWay> PsModWays(OwnedCar car, CarSpec spec, PartShop.Line line)
        {
            var mod = line.mod.Value;
            var o = Upgrades.OfferFor(S, car, spec, mod);
            return new List<PartWay>
            {
                new PartWay
                {
                    how = 0, icon = "hands", title = "DO IT YOURSELF", price = MenuKit.Money(o.price),
                    line1 = "SKILL " + o.skillReq + ", YOURS " + Mathf.FloorToInt(S.mechSkill) + ": 100% SURE",
                    line2 = "ON THE CAR TODAY  ·  NO SHOP TAKES THIS JOB",
                    no = (o.available ? null : o.blockedReason ?? "NOT FOR THIS CAR") ?? PsSkillNo(o.canDiy, o.skillReq) ??
                         PsUpper(CarWhere.RefuseWork(S, car, CarWhere.VenueDiy)) ?? PsShort(o.price),
                    button = "BUY + INSTALL IT MYSELF   " + MenuKit.Money(o.price), under = "On the car today. You learn from the job.",
                    go = () =>
                    {
                        string err = Upgrades.OrderMod(S, car, spec, mod);
                        LifeSimManager.Save();
                        Rebuild();
                        Toast(err ?? o.name.ToLowerInvariant() + " installed");
                    },
                },
            };
        }

        // ---------------- fitted, or shut ----------------

        /// <summary>The stage (or part) is on the car: say so; the ways on are the next stage, the tuning page, and the engine back to stock.</summary>
        void PsFittedPanel(OwnedCar car, CarSpec spec, PartShop.Line line, float x, float y, float w)
        {
            const float Bh = 58f, Gap = 10f;
            float btnTop = PsFloor + Bh;
            int fitted = PartShop.StageOf(car, spec, line);
            bool full = fitted >= PartShop.MaxStage(line);
            var row = PsOpenRow(car, spec, line, fitted);
            PsPanel(x, y, w, Mathf.Min(150f, y - btnTop - 8f), "check", MenuKit.Good, line.IsLadder && full ? "FULLY BUILT" : "ON THE CAR",
                row.HasValue ? "Its settings are open on the tuning page." : "It works as it is: there is nothing to set.");
            bool engine = (line.IsLadder ? line.kind == Upgrades.Kind.Power : line.mod == Upgrades.Mod.Supercharger) && Upgrades.RevertRefuses(S, car, spec) == null;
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
        void PsShutPanel(OwnedCar car, CarSpec spec, string shut, float x, float y, float w)
        {
            const float Bh = 58f;
            float btnTop = PsFloor + Bh;
            bool can = Upgrades.RevertRefuses(S, car, spec) == null;
            PsPanel(x, y, w, Mathf.Min(150f, y - btnTop - 8f), "lock", MenuKit.Accent, shut,
                can ? "One engine, one path. Back to stock opens both." : "One engine, one path. Wait until the job is done.");
            if (can) PsRevert(car, spec, x, btnTop, w, Bh);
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
