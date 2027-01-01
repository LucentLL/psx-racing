using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace PSXRacing.LifeSim
{
    /// <summary>One thing the player can say: its words are a key of the table (PhoneTexts), it shows only when
    /// <see cref="when"/> says so, and <see cref="go"/> does it and names the next node (null: that was the call).</summary>
    public sealed class TalkAnswer
    {
        public string key;
        /// <summary>PIZZA, REGULAR, STREET, TRACK, MECHANIC, CASH: what lets the player say it. Never said when he has not got it.</summary>
        public string tag;
        public Func<Talk, bool> when;
        public Func<Talk, string> go;
        /// <summary>The small line under it: a price, a time.</summary>
        public Func<Talk, string> under;
        /// <summary>It needs somebody on the line: not offered to a machine.</summary>
        public bool live;
        /// <summary>More than six at once: the highest goes first. 0 stays.</summary>
        public int spare;
        /// <summary>Words that are not in the table (a car's name).</summary>
        public Func<Talk, string> words;
    }

    /// <summary>One moment of a call: what they say, a line of the narrator's where it says something, and the answers.</summary>
    public sealed class TalkNode
    {
        public string id;
        public Func<Talk, string> line, note;
        public TalkAnswer[] answers;
        /// <summary>Answers made on the spot (one per car, one per job); before <see cref="answers"/>.</summary>
        public Func<Talk, List<TalkAnswer>> more;
        /// <summary>The work order is on the page.</summary>
        public bool sheet;
    }

    /// <summary>One call in progress. Nothing here is saved: what counts is in the shop's case (ShopTalk).</summary>
    public sealed class Talk
    {
        public LifeState s;
        /// <summary>The call this is said on (what it is about, and what comes of it), or null for a talk without a phone line.</summary>
        public PhoneCall call;
        public Place place;
        public OwnedCar car;
        /// <summary>The block the call is made in: a call does not outlive it.</summary>
        public int ord;
        public string node = "";
        /// <summary>The key of what they say, when it is not the node's own line; read once.</summary>
        public string say;
        /// <summary>Nobody is in: a tape answers and takes the message.</summary>
        public bool machine;
        /// <summary>The call goes on somewhere else: "tow", "tow:home", "cab" (the page does it, then clears it).</summary>
        public string door;
        // what the player has said about a car that is not there yet
        public string hint = "";
        public bool blank;
        /// <summary>The color he picked for a car that is not there yet (PhoneTalk.Color.cs).</summary>
        public int color = -1;
        // ---- the people who are not a shop (PhoneTalk.More.cs) ----
        /// <summary>The ad the call is about, and the visit that holds the car itself (its faults, what the seller will take).</summary>
        public CarListing ad;
        public Viewing visit;
        /// <summary>The player's own ad somebody calls about.</summary>
        public CarAd offer;
        public YardPart part;
        public EventDef ev;
        /// <summary>The part of the state the roads are being read from; the seller has said himself what the car does.</summary>
        public string area = "city";
        public bool told;
        /// <summary>The block a shift or a meet was let go of; which rack is read out (-1: what fits the car).</summary>
        public int day, road = -1, shelf = -1;
        /// <summary>A narrator's line that belongs to what was just said, until the talk moves on; the reason somebody gave.</summary>
        public string note, why = "";
        /// <summary>An event's entry when it is not the listed one (0: it is), and that it has been talked about.</summary>
        public int fee;
        public bool dealt;
        /// <summary>The pizza order somebody calls about (PhoneTalk.Orders.cs), and what has been asked about it.</summary>
        public PizzaRun.Order order;
        public int asked;
        /// <summary>Who is speaking, when it is not the place itself: an address, a club, nobody's name. Null: the place.</summary>
        public string who;
        public ShopCase c => ShopTalk.CaseOf(s, car);
        /// <summary>The case, when it is this place's.</summary>
        public ShopCase Case { get { var x = c; return x != null && place != null && x.place == place.id ? x : null; } }
        /// <summary>Which of the lists of jobs is up, when there are more than fit (shop.pick).</summary>
        public int page;
        int turn;
        public int Turn => turn;
        public string Said { get; private set; }
        /// <summary>Nobody said that: it is told (their tape is running), so no quotation marks.</summary>
        public bool Told { get; private set; }
        public string Note { get; private set; }

        /// <summary>Go to a node and say its line once.</summary>
        public void Enter(string id)
        {
            if (node != id) { page = 0; note = null; }
            ord = Duty.NowOrd(s);
            node = id;
            turn = s.day * 3 + s.slotIndex + place.id.Length;
            var n = PhoneTalk.Node(id);
            string key = say ?? n.line(this);
            say = null;
            Said = PhoneTalk.Fill(this, PhoneTexts.Get(place, key, turn));
            Told = key == "shop.tape" || key == "shop.short.tape" || Said.StartsWith("(", StringComparison.Ordinal);
            string nk = n.note != null ? n.note(this) : null;
            Note = nk == null ? "" : PhoneTalk.Fill(this, PhoneTexts.Get(place, nk, turn));
        }

        /// <summary>Is there still something to talk about: the same block, the same car, its case where the call needs one?</summary>
        public bool Live => ord == Duty.NowOrd(s) && (car == null || s.FindCar(car.id) == car) && (ad == null || s.newspaper.Contains(ad)) && (offer == null || s.carAds.Contains(offer)) && !(Case == null && PhoneTalk.Node(node).sheet);

        public List<TalkAnswer> Answers() => PhoneTalk.AnswersFor(this);

        /// <summary>The player says it. False: that ended the call.</summary>
        public bool Choose(TalkAnswer a)
        {
            if (a == null || a.go == null) return true;
            string next = a.go(this);
            if (next == null) return false;
            Enter(next);
            return true;
        }
    }

    /// <summary>
    /// THE CALLS AS DATA (owner, 2026-12-24: a dialogue tree whose special options come from "Pizza relationship, business
    /// relationship (repeat or good paying customer), Street Cred (Legal or Illegal), Mechanical knowledge, Money"). A node says a
    /// line and offers answers; an answer has its condition and its effect. The words are in Resources/PhoneTexts.txt, the
    /// effects are ShopTalk's. Everybody who is not a shop: PhoneTalk.More.cs.
    ///
    /// ONE FAVOR A VISIT: PIZZA buys time, REGULAR money, TRACK thoroughness, STREET a word or a late night; the player picks one.
    /// CASH and MECHANIC are not favors and always count.
    /// </summary>
    public static partial class PhoneTalk
    {
        public const int MaxAnswers = 6;
        public const string Pizza = "PIZZA", Regular = "REGULAR", Street = "STREET", Track = "TRACK", Mechanic = "MECHANIC", Cash = "CASH";

        static Dictionary<string, TalkNode> nodes;
        public static TalkNode Node(string id)
        {
            if (nodes == null) Build();
            return id != null && nodes.TryGetValue(id, out var n) ? n : null;
        }
        /// <summary>The answers made before anybody asks.</summary>
        public static void Ready() { if (nodes == null) Build(); }
        public static IEnumerable<TalkNode> Nodes { get { if (nodes == null) Build(); return nodes.Values; } }

        // =================== opening a call ===================

        /// <summary>Does a call to this place run on nodes (or on the page's own list of options)?</summary>
        public static bool Has(Place p) => p != null && (ShopTalk.Talks(p) || HasMore(p.kind));

        /// <summary>The player dials. <paramref name="about"/>: the car the call is about, or null for the most pressing one.</summary>
        public static Talk Call(LifeState s, Place p, OwnedCar about = null)
        {
            var t = new Talk { s = s, place = p, machine = !ShopTalk.AnswersNow(s, p) };
            if (about == null && ShopTalk.Talks(p)) ShopTalk.CardState(s, p, out _, out about);
            t.car = about;
            if (t.machine) t.say = "shop.closed";
            t.Enter(StartNode(t));
            return t;
        }

        /// <summary>They call: the message is what they say, and the call goes on from there.</summary>
        public static Talk PickUp(LifeState s, PhoneMessage m)
        {
            var p = Places.ById(m.place);
            var car = s.FindCar(m.carId);
            if (!Has(p) || car == null) return null;
            var t = new Talk { s = s, place = p, car = car };
            ShopTalk.Heard(s, t.c);
            m.heard = true;
            t.say = MessageKey(t, m);
            t.Enter(StartNode(t));
            return t;
        }

        /// <summary>What a message says, as a key of the table.</summary>
        public static string MessageKey(Talk t, PhoneMessage m)
        {
            switch (m.kind)
            {
                case ShopTalk.MsgEstimate: return t.Case != null && ShopTalk.Listed(t.Case).Count == 0 ? "shop.called.none" : "shop.called.estimate";
                case ShopTalk.MsgBlank: return t.Case != null && t.Case.dropped.Count > 0 ? "shop.called.blank.but" : "shop.called.blank";
                case ShopTalk.MsgReady: return ShopTalk.BillOf(t.Case) > 0 ? "shop.called.ready" : "shop.called.ready.free";
                case ShopTalk.MsgMore: return "shop.called.more";
                default: return "shop.called.orders";
            }
        }

        /// <summary>The words of a message on the machine.</summary>
        public static string MessageText(LifeState s, PhoneMessage m)
        {
            var t = new Talk { s = s, place = Places.ById(m.place), car = s.FindCar(m.carId) };
            return t.place == null || t.car == null ? "" : Fill(t, PhoneTexts.Get(t.place, MessageKey(t, m), 0));
        }

        /// <summary>Where a call about this car begins.</summary>
        static string StartNode(Talk t)
        {
            string more = MoreStart(t);
            if (more != null) return more;
            var c = t.Case;
            if (t.car == null) return "shop.hello";
            if (c != null)
                switch (c.state)
                {
                    case ShopTalk.Expected: return "shop.expected";
                    case ShopTalk.Looking: return "shop.looking";
                    case ShopTalk.Estimate: return EstimateNode(t);
                    case ShopTalk.Ready: return "shop.ready";
                }
            if (CarWhere.AwayJob(t.s, t.car) != null && CarWhere.CarAt(t.s, t.car, t.place)) { ShopTalk.OnTheLift(t.s, t.car, t.place); return "shop.working"; }
            if (CarWhere.StandPlace(t.s, t.car) == t.place)
            {
                if (c == null) ShopTalk.Arrived(t.s, t.car);
                return "shop.here";
            }
            t.car = null;
            return "shop.hello";
        }

        static string EstimateNode(Talk t) => ShopTalk.Listed(t.Case).Contains("eng") ? "shop.engine" : "shop.estimate";

        // =================== the answers on the page ===================

        public static List<TalkAnswer> AnswersFor(Talk t)
        {
            var n = Node(t.node);
            var l = new List<TalkAnswer>();
            if (n.more != null) l.AddRange(n.more(t));
            if (n.answers != null)
                foreach (var a in n.answers)
                    if ((!a.live || !t.machine) && (a.when == null || a.when(t))) l.Add(a);
            while (l.Count > MaxAnswers)
            {
                int at = -1;
                for (int i = 0; i < l.Count; i++) if (l[i].spare > 0 && (at < 0 || l[i].spare >= l[at].spare)) at = i;
                if (at < 0) { l.RemoveRange(MaxAnswers, l.Count - MaxAnswers); break; }
                l.RemoveAt(at);
            }
            return l;
        }

        public static string Words(Talk t, TalkAnswer a) =>
            a.words != null ? a.words(t) : Fill(t, PhoneTexts.Get(t.place, "ask." + a.key, t.Turn));

        // =================== the words in braces ===================

        public static string Fill(Talk t, string words)
        {
            if (string.IsNullOrEmpty(words) || words.IndexOf('{') < 0) return words ?? "";
            var sb = new StringBuilder();
            int i = 0;
            while (i < words.Length)
            {
                int a = words.IndexOf('{', i), b = a < 0 ? -1 : words.IndexOf('}', a);
                if (a < 0 || b < 0) { sb.Append(words, i, words.Length - i); break; }
                sb.Append(words, i, a - i).Append(Word(t, words.Substring(a + 1, b - a - 1)));
                i = b + 1;
                if (sb.Length > 0 && sb[sb.Length - 1] == '.' && i < words.Length && words[i] == '.') i++;   // ("It's Night Owl Cab Co.": the name's own period ends the sentence)
            }
            return Capitals(sb.ToString().Replace("  ", " ").Trim());
        }

        /// <summary>Every sentence begins with a capital, whatever word was filled in at its start ("tomorrow morning.").</summary>
        static string Capitals(string words)
        {
            var sb = new StringBuilder(words);
            bool start = true;
            for (int i = 0; i < sb.Length; i++)
            {
                char c = sb[i];
                if (char.IsLetterOrDigit(c)) { if (start) sb[i] = char.ToUpperInvariant(c); start = false; }
                else if ((c == '.' || c == '?' || c == '!') && i + 1 < sb.Length && sb[i + 1] == ' ') start = !(c == '.' && i > 1 && sb[i - 1] == 'o' && sb[i - 2] == 'C');   // ("Night Owl Cab Co. here")
            }
            return sb.ToString();
        }

        /// <summary>"SAT NIGHT" the way it is said: Saturday night.</summary>
        public static string SayWhen(string caps)
        {
            var w = (caps ?? "").ToLowerInvariant().Split(' ');
            string[] full = { "sunday", "monday", "tuesday", "wednesday", "thursday", "friday", "saturday" };
            foreach (var d in full) if (w[0].Length >= 3 && d.StartsWith(w[0], StringComparison.Ordinal)) { w[0] = char.ToUpperInvariant(d[0]) + d.Substring(1); break; }
            return string.Join(" ", w);
        }

        /// <summary>The older lines of the truck and the insurer write names in capitals: said, they are names.</summary>
        public static string Speak(LifeState s, string line)
        {
            if (string.IsNullOrEmpty(line)) return line ?? "";
            foreach (var p in Places.All) if (!string.IsNullOrEmpty(p.name)) line = line.Replace(p.name, Title(p.name));
            foreach (var c in s.cars)
            {
                if (string.IsNullOrEmpty(c.displayName)) continue;
                var parts = c.displayName.Split(' ');
                string two = parts.Length <= 2 ? c.displayName : parts[0] + " " + parts[1], say = CarWord(c);
                line = line.Replace(c.displayName, say).Replace(two.ToUpperInvariant(), say).Replace(two, say);
            }
            return line;
        }

        static string Word(Talk t, string w)
        {
            var s = t.s;
            var c = t.Case;
            string more = MoreWord(t, w);
            if (more != null) return more;
            switch (w)
            {
                case "why": return t.why;
                case "partswhen": return PartsWhen(t);
                case "place": return Title(t.place.name);
                case "car": return CarWord(t.car);
                case "acar": return An(CarWord(t.car));
                case "other": return CarWord(Other(t));
                case "dealer": return Title(CarWhere.DealerName);
                case "paintshop": return Title(BodyShop.Shop.name);
                case "body": return NotHis(t) ? " " + Fill(t, PhoneTexts.Get(t.place, "shop.body", 0)) : "";
                case "insurer": return Title(HomeCalls.InsurerName);
                case "money": return MenuKit.Money(s.money);
                case "open": return MenuKit.Money(ShopTalk.OpenBills(s));
                case "left": return MenuKit.Money(Mathf.Max(0, s.money - ShopTalk.OpenBills(s)));
                case "fee": return MenuKit.Money(HomeCalls.PlacePrice(t.place.id, Inspection.ProListCost(t.car ?? s.ActiveCar, t.place.kind == PlaceKind.Dealer ? Inspection.Pro.Dealer : Inspection.Pro.Mechanic)));
                case "due": return c == null ? "soon" : WhenSay(s, c.due);
                case "when":
                {
                    var job = CarWhere.AwayJob(s, t.car);
                    return job == null ? "now" : WhenSay(s, Duty.Ord(job.readyDay, job.readySlot));
                }
                case "bill": return MenuKit.Money(ShopTalk.BillOf(c));
                case "total": return MenuKit.Money(c == null ? 0 : ShopTalk.Total(s, c, ShopTalk.Listed(c)));
                case "dropped":
                {
                    if (c == null || c.dropped.Count == 0) return "nothing";
                    return c.dropped.Count == 1 ? NounThe(c.dropped[0]) : NounThe(c.dropped[0]) + " and " + (c.dropped.Count == 2 ? NounThe(c.dropped[1]) : (c.dropped.Count - 1) + " more");
                }
                case "dropwhy": return c == null ? "" : c.dropWhy;
                case "find": return c == null ? "" : FindSay(t, c);
                case "prices": return c == null ? "" : PricesSay(t, c);
                case "rebuild": return MenuKit.Money(LifeRules.EngineJobPrice(t.car, LifeRules.JobRebuild));
                case "swap": return MenuKit.Money(LifeRules.EngineJobPrice(t.car, LifeRules.JobSwap));
                case "cut": return c == null || c.bill.Count == 0 ? "" : MenuKit.Money(Mathf.Abs(c.bill[c.bill.Count - 1].price));
                case "rushcash": return MenuKit.Money(c == null ? ShopTalk.RushMin : ShopTalk.RushPrice(c));
                case "lookcash": return MenuKit.Money(ShopTalk.LookNowCash);
                case "jobs": return (ShopTalk.CountOf(s, t.place.id)?.jobs ?? 0).ToString();
                case "pad": return c == null || c.padding.Count == 0 ? "" : Noun(c.padding[0], false);
                case "symptom": return FaultSymptoms.StarterSymptom(SuspectId(t));
                case "system": return ShopTalk.SystemWord(SuspectId(t));
                case "lot": return LotSay(s);
            }
            return "{" + w + "}";
        }

        static string SuspectId(Talk t) => ShopTalk.Suspect(t.s, t.car)?.id ?? "";

        /// <summary>"DELMAR AUTO" as it is said: Delmar Auto.</summary>
        public static string Title(string caps)
        {
            var sb = new StringBuilder((caps ?? "").ToLowerInvariant());
            bool start = true;
            for (int i = 0; i < sb.Length; i++)
            {
                if (start && char.IsLetter(sb[i])) { sb[i] = char.ToUpperInvariant(sb[i]); start = false; }
                else if (!char.IsLetterOrDigit(sb[i]) && sb[i] != '\'' && sb[i] != '.') start = true;
            }
            return sb.ToString().Replace("The Night Shift", "the Night Shift");
        }

        static List<(string low, string said)> names;

        /// <summary>A line of capitals written as a sentence: small letters, but its names stay names ("an invitation from the Japanese Club",
        /// "a Japanese-built car", "withdrew from the Front Drive Cup").</summary>
        public static string Sentence(string caps)
        {
            if (string.IsNullOrEmpty(caps)) return caps ?? "";
            if (names == null)
            {
                var all = new List<string> { "JAPANESE", "AMERICAN", "EUROPEAN", "CAROLINA", "CHARLOTTE", "EASTSIDE LOT", "TONY'S" };
                foreach (var c in Clubs.All) all.Add(c.name);
                foreach (var e in Events.All) all.Add(e.name);
                foreach (var p in Places.All) all.Add(p.name);
                foreach (var t in TrackCatalog.All) all.Add(t.name);
                var list = new List<(string low, string said)>();
                foreach (var n in all)
                {
                    if (string.IsNullOrEmpty(n)) continue;
                    string said = Title(n);
                    if (said.StartsWith("The ", StringComparison.Ordinal)) said = "the " + said.Substring(4);
                    list.Add((n.ToLowerInvariant(), said));
                }
                foreach (var code in new[] { "FF", "FR", "MR", "RR", "4WD", "Y2K", "NC", "I-77", "I-85", "I-277", "I-485" }) list.Add((code.ToLowerInvariant(), code));
                foreach (var road in new[] { "74", "221", "321" }) list.Add(("us " + road, "US " + road));
                list.Sort((a, b) => b.low.Length.CompareTo(a.low.Length));   // (the whole name before a word of it)
                names = list;
            }
            string s = caps.ToLowerInvariant();
            foreach (var (low, said) in names)
                for (int at = s.IndexOf(low, StringComparison.OrdinalIgnoreCase); at >= 0; at = s.IndexOf(low, at + low.Length, StringComparison.OrdinalIgnoreCase))
                {
                    int end = at + low.Length;
                    if ((at > 0 && char.IsLetterOrDigit(s[at - 1])) || (end < s.Length && char.IsLetterOrDigit(s[end]))) continue;
                    if (char.IsUpper(s[at]) && low.IndexOf(' ') < 0 && said.Length > 5) continue;   // already part of a longer name
                    s = s.Substring(0, at) + said + s.Substring(end);
                }
            return s;
        }

        /// <summary>A car the way people say it: the first two words of its name.</summary>
        public static string CarWord(OwnedCar car)
        {
            return CarWord(car != null ? car.displayName : null);
        }

        public static string CarWord(string name)
        {
            if (string.IsNullOrEmpty(name)) return "car";
            var parts = new List<string>(name.Split(' '));
            parts.RemoveAll(p => p.Length == 0 || p[0] == '`');                                  // the year is not said
            if (parts.Count > 2 && string.Equals(parts[0], parts[1], StringComparison.OrdinalIgnoreCase)) parts.RemoveAt(0);   // "Mazda Mazda 323F"
            if (parts.Count > 3 && parts[1] == "Motor" && parts[2] == "Sport") parts.RemoveRange(1, 2);
            int say = parts.Count > 2 && Array.IndexOf(HalfNames, parts[1]) >= 0 ? 3 : 2;
            string w = "";
            for (int i = 0; i < parts.Count && i < say; i++) w += (i > 0 ? " " : "") + (Spoken(parts[i]) ? parts[i][0] + parts[i].Substring(1).ToLowerInvariant() : parts[i]);
            return w;
        }

        // ---- WHICH CAR (owner's pictures, 2026-12-26: "My Honda Civic." three times): what tells one from another of the same name ----

        /// <summary>
        /// The car as he says it where he has to choose between <paramref name="among"/>: "Honda Civic"; beside another Civic
        /// "'91 Honda Civic", or with its trim ("Honda Civic SiR-II"), or its color ("red Honda Civic") - no more than it takes.
        /// Two that are alike in all of it have their miles, and after that their place in the row.
        /// </summary>
        public static string CarTold(IList<OwnedCar> among, OwnedCar car)
        {
            string word = CarWord(car);
            if (car == null || among == null) return word;
            var alike = new List<OwnedCar>();
            foreach (var c in among) if (c != null && c != car && CarWord(c) == word) alike.Add(c);
            if (alike.Count == 0) return word;
            string year = CarYear(car), trim = CarTrim(car), color, front = "", behind = "";
            if (year != "" && alike.RemoveAll(c => CarYear(c) != year) > 0) front = "'" + year + " ";
            var others = alike.FindAll(c => CarTrim(c) != trim);
            if (others.Count > 0 && trim != "") behind = " " + TrimSaid(trim, others);   // (a plain NSX beside a Type S is just the NSX: the other one has its trim)
            alike.RemoveAll(others.Contains);
            if (alike.Count > 0 && (color = CarColor(car)) != "" && alike.RemoveAll(c => CarColor(c) != color) > 0) front = color + " " + front;
            if (alike.Count > 0)
            {
                string miles = Miles(car);
                if (alike.RemoveAll(c => Miles(c) != miles) > 0) behind += " with " + miles + " miles";
            }
            if (alike.Count > 0)
            {
                int at = 0;
                foreach (var c in among) { if (c == car) break; if (alike.Contains(c)) at++; }
                string[] nth = { "first", "second", "third", "fourth", "fifth", "sixth" };
                behind += ", the " + (at < nth.Length ? nth[at] : (at + 1) + "th") + " one";
            }
            return front + word + behind;
        }

        /// <summary>The same at the beginning of a line.</summary>
        public static string CarToldFirst(IList<OwnedCar> among, OwnedCar car)
        {
            string w = CarTold(among, car);
            return w.Length > 0 && char.IsLower(w[0]) ? char.ToUpperInvariant(w[0]) + w.Substring(1) : w;
        }

        static string Miles(OwnedCar c) => c.odoMiles.ToString("N0", System.Globalization.CultureInfo.InvariantCulture);

        /// <summary>"91" of "Honda CIVIC SiR-II (EG) `91", or nothing.</summary>
        static string CarYear(OwnedCar c)
        {
            string n = c.displayName ?? "";
            int at = Mathf.Max(n.LastIndexOf('`'), n.LastIndexOf('\''));
            return at >= 0 && at + 3 <= n.Length && char.IsDigit(n[at + 1]) && char.IsDigit(n[at + 2]) ? n.Substring(at + 1, 2) : "";
        }

        static string CarColor(OwnedCar c)
        {
            var def = Paint.DefFor(CarCatalog.Get(c));
            string w = def != null ? Showroom.PaintName(def, Paint.SkinFor(c)) : null;
            return string.IsNullOrEmpty(w) ? "" : w.ToLowerInvariant();
        }

        /// <summary>What stands in its name after the part that is said, without the maker's code in brackets and the year.</summary>
        static string CarTrim(OwnedCar c)
        {
            string n = c.displayName ?? "";
            for (int a = n.IndexOf('('), b; a >= 0 && (b = n.IndexOf(')', a)) > a; a = n.IndexOf('(')) n = n.Remove(a, b - a + 1);
            var said = new List<string>(CarWord(c).Split(' '));
            var l = new List<string>();
            foreach (var p in n.Split(' '))
            {
                if (p.Length == 0 || p == "-" || p[0] == '`' || p[0] == '\'') continue;
                int at = said.FindIndex(x => string.Equals(x, p, StringComparison.OrdinalIgnoreCase));
                if (at >= 0) { said.RemoveAt(at); continue; }
                l.Add(p);
            }
            return string.Join(" ", l);
        }

        /// <summary>As much of a trim as tells it from the others': all of a short one ("Type S"), one word of a long one ("CX" of "1500 3door CX").</summary>
        static string TrimSaid(string trim, List<OwnedCar> others)
        {
            if (trim.Length <= 10) return trim;
            string best = null;
            int most = -1;
            foreach (var w in trim.Split(' '))
            {
                if (others.Exists(o => (" " + CarTrim(o) + " ").IndexOf(" " + w + " ", StringComparison.Ordinal) >= 0)) continue;
                int n = (w.Length > 1 && w != "Type" && w != "Car" ? 200 : 0) + (Array.Exists(w.ToCharArray(), char.IsDigit) ? 0 : 100) + w.Length;
                if (n > most) { most = n; best = w; }
            }
            return best ?? trim;
        }

        /// <summary>Second words that are no name yet: "Alfa Romeo 156", "BMW M Coupe".</summary>
        static readonly string[] HalfNames = { "Romeo", "Martin", "Cars", "Super", "Mercedes", "M", "A" };

        /// <summary>A name (CIVIC is said Civic), not letters and numbers (RX-7, GT-R, NSX stay).</summary>
        static bool Spoken(string w)
        {
            if (w.Length < 4) return false;
            foreach (char c in w) if (!char.IsUpper(c)) return false;
            return true;
        }

        static readonly string[] Weekday = { "Friday", "Saturday", "Sunday", "Monday", "Tuesday", "Wednesday", "Thursday" };   // LifeRules.DowNames, in full
        static readonly string[] TodayAt = { "at dawn", "this morning", "around noon", "this afternoon", "this evening", "tonight" };
        static readonly string[] LaterAt = { "at dawn", "morning", "around noon", "afternoon", "evening", "night" };

        /// <summary>"this afternoon", "tomorrow morning", "Thursday morning".</summary>
        public static string WhenSay(LifeState s, int ord)
        {
            int day = ord / LifeRules.SlotCount, slot = ord % LifeRules.SlotCount, d = day - s.day;
            if (d <= 0) return TodayAt[slot];
            string on = d == 1 ? "tomorrow" : (d > 6 ? "next " : "") + Weekday[LifeRules.Dow(day)];
            return on + " " + LaterAt[slot];
        }

        static string Say(string code) => PhoneTexts.Get(null, "say." + code.Replace("f:", ""), 0);
        static string Noun(string code, bool capital)
        {
            string n = PhoneTexts.Get(null, "noun." + code.Replace("f:", ""), 0);
            if (n.StartsWith("the ", StringComparison.Ordinal) && !capital) return n.Substring(4);
            return capital ? char.ToUpperInvariant(n[0]) + n.Substring(1) : n;
        }

        /// <summary>What he found, in his words: the two worst, and that there is more.</summary>
        static string FindSay(Talk t, ShopCase c)
        {
            var l = ShopTalk.Listed(c);
            l.RemoveAll(x => x.StartsWith("eng", StringComparison.Ordinal));   // the engine is talked about first, on its own
            if (l.Count == 0) return "";
            var sb = new StringBuilder(Say(l[0]));
            if (l.Count > 1) sb.Append(' ').Append(Say(l[1]));
            if (ShopTalk.Urgent(t.car, l[0]) && l.Count < 3) sb.Append(' ').Append(PhoneTexts.Get(t.place, "find.urgent", 0));
            if (l.Count > 2) sb.Append(' ').Append(PhoneTexts.Get(t.place, "find.more", 0));
            return sb.ToString();
        }

        static string PricesSay(Talk t, ShopCase c)
        {
            var l = ShopTalk.Listed(c);
            if (l.Count == 0) return "";
            if (l.Count == 1) return Noun(l[0], true) + Verb(l[0]) + MenuKit.Money(ShopTalk.Total(t.s, c, l)) + ".";
            var sb = new StringBuilder(Noun(l[0], true)).Append(Verb(l[0])).Append(MenuKit.Money(ShopTalk.JobPrice(t.s, c, l[0])));
            sb.Append(l.Count == 2 ? ", " : ", ").Append(NounThe(l[1])).Append(Verb(l[1])).Append(MenuKit.Money(ShopTalk.JobPrice(t.s, c, l[1]))).Append('.');
            if (l.Count > 2) sb.Append(' ').Append(PhoneTexts.Get(t.place, "find.more", 0));
            return sb.ToString();
        }

        static string NounThe(string code) => PhoneTexts.Get(null, "noun." + code.Replace("f:", ""), 0);
        /// <summary>One thing is, several are.</summary>
        static string Verb(string code)
        {
            string n = NounThe(code);
            return n.EndsWith("s", StringComparison.Ordinal) && !n.EndsWith("glass", StringComparison.Ordinal) ? " are " : " is ";
        }

        static string LotSay(LifeState s)
        {
            if (s.dealerLot == null || s.dealerLot.Count == 0) return "Nothing this week.";
            int lo = int.MaxValue, hi = 0;
            foreach (var l in s.dealerLot) { lo = Mathf.Min(lo, l.price); hi = Mathf.Max(hi, l.price); }
            return s.dealerLot.Count + " cars, " + MenuKit.Money(lo) + " to " + MenuKit.Money(hi) + ".";
        }

        // =================== small questions the nodes ask ===================

        /// <summary>Another car of the player's that has business at this place.</summary>
        static OwnedCar Other(Talk t)
        {
            OwnedCar best = null;
            int rank = 0;
            foreach (var x in t.s.cars)
            {
                if (x == null || x == t.car) continue;
                int r = ShopTalk.CarState(t.s, x, t.place, out _);
                if (r > rank) { rank = r; best = x; }
            }
            return best;
        }

        static List<OwnedCar> AtHome(LifeState s)
        {
            var l = new List<OwnedCar>();
            foreach (var x in s.cars) if (x != null && !CarWhere.Away(s, x) && ShopTalk.CaseOf(s, x) == null) l.Add(x);
            // the ones in trouble first
            l.Sort((a, b) => Trouble(b).CompareTo(Trouble(a)));
            return l;
        }

        static int Trouble(OwnedCar x)
        {
            if (CrashFates.Undrivable(x) || x.engineBlown) return 100;
            int n = 0;
            foreach (var f in x.faults) if (f != null && !f.hidden) n++;
            return n;
        }

        static bool FavorUsed(Talk t) => ShopTalk.FavorUsed(t.Case);
        static bool Favor(Talk t, Func<bool> has) => !FavorUsed(t) && has();
        static bool Money(Talk t, int n) => t.s.money - ShopTalk.OpenBills(t.s) >= n;

        // ---- the paint shop (life148, BodyShop): the same case, the same estimate, the same bill ----
        static bool Body(Talk t) => ShopTalk.IsBody(t.place);
        /// <summary>The mechanic, about a car whose body wants work: not his.</summary>
        static bool NotHis(Talk t) => t.place != null && t.place.kind == PlaceKind.Mechanic && BodyShop.Left(t.s, t.car);
        static string BodyNote(Talk t) => !NotHis(t) ? null : t.Case != null && !string.IsNullOrEmpty(t.Case.sendOn) ? "note.body.sent" : "note.body";

        /// <summary>A body man looks up from the phone and walks round the car: no lift, no wait.</summary>
        static string BodyLook(Talk t)
        {
            ShopTalk.Look(t.s, t.Case);
            if (ShopTalk.Listed(t.Case).Count == 0) t.say = "shop.estimate.none";
            return "shop.estimate";
        }

        /// <summary>"JUST PAINT IT": on a dented car they say once what that gets him, and do it if he still wants it.</summary>
        static string PaintOnly(Talk t, bool sure)
        {
            var c = t.Case;
            if (c == null) return "paint.hello";
            ShopTalk.Look(t.s, c);
            c.priced = true;
            if (!c.jobs.Contains(BodyShop.PaintCode)) c.jobs.Add(BodyShop.PaintCode);
            if (!sure && BodyShop.Dented(t.s, t.car)) return "shop.dents";
            c.leftOut.AddRange(c.jobs.FindAll(j => j != BodyShop.PaintCode));
            return Do(t, ShopTalk.Listed(c), null);
        }

        static bool CanPaint(Talk t) => Body(t) && t.car != null && BodyShop.CanPaint(t.car) && Paint.InBooth(t.s, t.car) == null;

        static string LookNow(Talk t, string deal, int cash)
        {
            var c = t.Case;
            if (c == null) return "shop.hello";
            if (cash > 0) c.bill.Add(new BillLine { what = ShopTalk.LookedNow, price = cash });
            c.deals.Add(deal);
            ShopTalk.Look(t.s, c);
            if (ShopTalk.Listed(c).Count == 0) t.say = "shop.estimate.none";
            return EstimateNode(t);
        }

        static string Look(Talk t, string line)
        {
            var c = ShopTalk.StartLook(t.s, t.car, t.place, ShopTalk.FullDay(t.s, t.place));
            t.say = t.machine ? "shop.tape" : line ?? (c.blank ? "shop.look.blank" : "shop.look.ok");
            return "shop.bye";
        }

        /// <summary>Yes to a list of jobs: started, or why he will not start.</summary>
        static string Do(Talk t, List<string> codes, string line)
        {
            var c = t.Case;
            int total = ShopTalk.Total(t.s, c, codes);
            if (codes.Count > 0 && !ShopTalk.GoodForIt(t.s, t.place, total)) { if (t.machine) { t.Case.priced = true; t.say = "shop.short.tape"; } return "shop.short"; }
            string err = codes.Count == 0 ? "nothing" : ShopTalk.Order(t.s, c, codes);
            if (err != null) { t.say = "shop.pick.none"; return t.node; }
            ShopTalk.Heard(t.s, c);
            t.say = t.machine ? "shop.tape" : c.dropped.Count > 0 ? "shop.ordered.but" : line;
            return "shop.ordered";
        }

        static string Whatever(Talk t)
        {
            var c = t.Case;
            var pick = ShopTalk.Decide(t.s, c);
            if (pick.Count == 0) { t.say = "shop.whatever.nothing"; c.priced = true; return EstimateNode(t); }
            if (ShopTalk.Order(t.s, c, pick) != null) { t.say = "shop.whatever.nothing"; return EstimateNode(t); }
            ShopTalk.Heard(t.s, c);
            int lv = Relations.On ? Relations.Level(t.s, t.place.id) : 2;
            t.say = t.machine ? "shop.tape" : c.dropped.Count > 0 ? "shop.ordered.but" : lv >= 3 ? "shop.whatever.friend" : lv <= 1 ? "shop.whatever.cold" : "shop.whatever.ok";
            return "shop.ordered";
        }

        static string AsIs(Talk t)
        {
            var c = t.Case;
            ShopTalk.LeaveAsIs(t.s, c);
            t.say = t.machine ? "shop.tape" : ShopTalk.BillOf(c) > 0 ? "shop.leave" : "shop.leave.free";
            return "shop.ready";
        }

        static string Engine(Talk t, string job)
        {
            var c = t.Case;
            int at = c.jobs.IndexOf("eng");
            if (at < 0) return "shop.estimate";
            // the price of it has to be good before the rest is talked about
            if (!ShopTalk.GoodForIt(t.s, t.place, LifeRules.EngineJobPrice(t.car, job))) return "shop.short";
            c.jobs[at] = "eng:" + job;
            var l = ShopTalk.Listed(c);
            if (l.Count == 1) return Do(t, l, null);
            t.say = "shop.engine.then";
            return "shop.estimate";
        }

        static string Rush(Talk t, string tag, string line)
        {
            var c = t.Case;
            ShopTalk.Rush(t.s, c, tag == Cash ? ShopTalk.RushPrice(c) : 0);
            t.say = line;
            return t.node;
        }

        static bool CanRush(Talk t) => t.Case != null && ShopTalk.CanRush(t.s, t.Case);

        static string RushWhen(Talk t) => "READY " + WhenSay(t.s, ShopTalk.RushOrd(t.s, t.Case)).ToUpperInvariant();

        // =================== the nodes ===================

        static void Build()
        {
            nodes = new Dictionary<string, TalkNode>();
            void N(TalkNode n) => nodes[n.id] = n;
            BuildMore(N);
            BuildDyno(N);   // PhoneTalk.Dyno.cs
            BuildGoods(N, "clothes"); BuildGoods(N, "wheels");   // PhoneTalk.Goods.cs
            BuildMatters(N);

            var never = new TalkAnswer { key = "never", go = t => null, spare = 1 };
            var other = new TalkAnswer { key = "other", spare = 4, when = t => Other(t) != null, go = t => { t.car = Other(t); return StartNode(t); } };
            var cab = new TalkAnswer
            {
                key = "cab", when = t => t.car != null && !LifeRules.CannotMove(t.car) && CarWhere.WaitingAt(t.s, t.car) && HomeCalls.TaxiRefusal(t.s) == null,
                under = t => MenuKit.Money(HomeCalls.TaxiReturnFare) + " FARE  ·  ONE BLOCK", go = t => { t.door = "cab"; return t.node; },
            };
            var towHome = new TalkAnswer
            {
                key = "towhome", when = t => t.car != null && CarWhere.WaitingAt(t.s, t.car), under = t => HomeCalls.TowName + "  ·  " + MenuKit.Money(HomeCalls.TowFee),
                go = t => { t.door = "tow:home"; return t.node; },
            };
            var later = new TalkAnswer { key = "later", go = t => null };
            var thanks = new TalkAnswer { key = "thanks", go = t => null };

            TalkAnswer Now(string key, string tag, Func<Talk, bool> has, string deal, int cash) => new TalkAnswer
            {
                key = key, tag = tag, live = true, spare = tag == Cash ? 3 : 2, when = t => t.Case != null && !Body(t) && has(t), go = t => LookNow(t, deal, cash),
            };
            var nowPizza = Now("looknow.pizza", Pizza, t => Favor(t, () => ShopTalk.Pizza(t.s, t.place)), ShopTalk.DealLookNow, 0);
            var nowRegular = Now("looknow.regular", Regular, t => Favor(t, () => ShopTalk.Regular(t.s, t.place)), ShopTalk.DealLookNow, 0);
            var nowCash = Now("looknow.cash", Cash, t => Money(t, ShopTalk.LookNowCash) , ShopTalk.DealLookCash, ShopTalk.LookNowCash);

            var hint = new TalkAnswer
            {
                key = "hint", tag = Mechanic, spare = 2, when = t => t.Case != null && !Body(t) && t.Case.hint == "" && SuspectId(t) != "",
                go = t => { t.Case.hint = SuspectId(t); return t.Case.state == ShopTalk.Looking ? HintLate(t) : Look(t, "shop.look.hint"); },
            };

            // ---- nothing of yours is there ----
            N(new TalkNode
            {
                id = "shop.hello",
                line = t => { int lv = Relations.On ? Relations.Level(t.s, t.place.id) : 2; return lv >= 3 ? "shop.hello.friend" : lv <= 1 ? "shop.hello.cold" : "shop.hello"; },
                note = t => t.machine ? "note.tape" : null,
                answers = new[]
                {
                    new TalkAnswer
                    {
                        key = "bring", when = t => AtHome(t.s).Count > 0,
                        go = t => { var h = AtHome(t.s); if (h.Count == 1) { t.car = h[0]; return "shop.what"; } return "shop.which"; },
                    },
                    PartsHello,
                    new TalkAnswer { key = "lot", live = true, when = t => t.place.kind == PlaceKind.Dealer, go = t => { if (t.s.dealerLot.Count == 0) CarMarket.RefreshLot(t.s); t.say = "shop.lot"; return t.node; } },
                    new TalkAnswer { key = "fee", live = true, when = t => t.s.ActiveCar != null, go = t => { t.say = "shop.fee"; return t.node; } },
                    new TalkAnswer
                    {
                        key = "street", tag = Street, live = true,
                        when = t => t.place.id == "mechanic" && Relations.On && t.s.streetRep >= ShopTalk.StreetWordNeeds && !Places.Learned(t.s, Relations.NightShiftId),
                        go = t => { Places.Learn(t.s, Relations.NightShiftId, "a word on the phone"); t.say = "shop.street.ok"; return t.node; },
                    },
                    never,
                },
            });
            N(new TalkNode
            {
                id = "shop.which", line = t => "shop.which",
                more = t =>
                {
                    var l = new List<TalkAnswer>();
                    foreach (var x in AtHome(t.s))
                    {
                        if (l.Count >= MaxAnswers - 1) break;
                        var car = x;
                        l.Add(new TalkAnswer
                        {
                            key = "car", words = tt => CarToldFirst(AtHome(tt.s), car), go = tt => { tt.car = car; return Body(tt) ? "shop.how" : "shop.what"; },
                            under = _ => CrashFates.Undrivable(car) || car.engineBlown ? "WON'T DRIVE" : Trouble(car) > 0 ? "SOMETHING IS WRONG WITH IT" : "NOTHING WRONG THAT YOU KNOW OF",
                        });
                    }
                    return l;
                },
                answers = new[] { never },
            });
            N(new TalkNode
            {
                id = "shop.what", line = t => "shop.what", note = t => "note.look",
                answers = new[]
                {
                    new TalkAnswer { key = "lookover", go = t => { t.hint = ""; t.blank = false; return "shop.how"; } },
                    new TalkAnswer { key = "hint", tag = Mechanic, when = t => SuspectId(t) != "", go = t => { t.hint = SuspectId(t); t.blank = false; return "shop.how"; } },
                    new TalkAnswer { key = "whatever.car", go = t => { t.hint = ""; t.blank = true; return "shop.how"; } },
                    never,
                },
            });
            N(new TalkNode
            {
                id = "shop.how", line = t => "shop.how",
                answers = new[]
                {
                    new TalkAnswer
                    {
                        key = "drive", when = t => LifeRules.DriveRefusal(t.s, t.car) == null,
                        go = t => { ShopTalk.Expect(t.s, t.car, t.place, t.hint, t.blank); t.say = t.machine ? "shop.tape" : "shop.expect.drive"; return "shop.bye"; },
                    },
                    new TalkAnswer
                    {
                        key = "truck", under = t => HomeCalls.TowName + "  ·  " + MenuKit.Money(HomeCalls.TowFee),
                        go = t => { ShopTalk.Expect(t.s, t.car, t.place, t.hint, t.blank); t.door = "tow"; t.say = t.machine ? "shop.tape" : "shop.expect.truck"; return "shop.bye"; },
                    },
                    never,
                },
            });
            N(new TalkNode { id = "shop.bye", line = t => "shop.bye", answers = new[] { thanks, other } });

            // ---- they expect it ----
            N(new TalkNode
            {
                id = "shop.expected", line = t => "shop.expected",
                answers = new[]
                {
                    new TalkAnswer { key = "onway", go = t => null },
                    new TalkAnswer { key = "truck", under = t => HomeCalls.TowName + "  ·  " + MenuKit.Money(HomeCalls.TowFee), go = t => { t.door = "tow"; return t.node; } },
                    ColorAnswer,
                    new TalkAnswer { key = "notcoming", go = t => { ShopTalk.NotComing(t.s, t.car); t.say = "shop.notcoming"; if (Body(t)) return "paint.hello"; t.car = null; return "shop.hello"; } },
                    other,
                },
            });

            // ---- it is there, and nobody has said what for ----
            N(new TalkNode
            {
                id = "shop.here", line = t => "shop.here", note = t => t.machine ? "note.tape" : Body(t) ? null : "note.look",
                answers = new[]
                {
                    new TalkAnswer
                    {
                        key = "look",
                        go = t => !t.machine && Body(t) ? BodyLook(t) : !t.machine && ShopTalk.FullDay(t.s, t.place) ? "shop.full" : Look(t, null),
                    },
                    new TalkAnswer { key = "paint.only", live = true, when = CanPaint, words = PaintOnlyWords, go = t => PaintOnly(t, false), under = t => MenuKit.Money(BodyShop.PaintPrice(t.s, t.car)) },
                    ColorAnswer,
                    new TalkAnswer
                    {
                        key = "known", spare = 1, when = t => !Body(t) && Known(t).Count > 0,
                        go = t =>
                        {
                            var c = t.Case;
                            ShopTalk.KnownWork(t.s, c);
                            t.say = ShopTalk.Listed(c).Count == 0 ? "shop.known.none" : null;
                            return EstimateNode(t);
                        },
                    },
                    new TalkAnswer { key = "whatever", go = t => { if (Body(t) && !t.machine) { ShopTalk.Look(t.s, t.Case); return Whatever(t); } t.Case.blank = true; return Look(t, null); } },
                    hint, nowPizza, nowRegular, nowCash,
                    PartsHere,
                    new TalkAnswer { key = "asis", go = AsIs },
                    other,
                },
            });
            N(new TalkNode
            {
                id = "shop.full", line = t => "shop.full",
                answers = new[] { new TalkAnswer { key = "tomorrow", go = t => Look(t, null) }, nowPizza, nowRegular, nowCash, new TalkAnswer { key = "asis", go = AsIs } },
            });
            N(new TalkNode
            {
                id = "shop.looking", line = t => t.Case != null && t.Case.blank ? "shop.look.blank" : "shop.looking",
                answers = new[]
                {
                    new TalkAnswer { key = "callme", go = t => null },
                    new TalkAnswer { key = "whatever", when = t => t.Case != null && !t.Case.blank, go = t => { t.Case.blank = true; t.say = t.machine ? "shop.tape" : "shop.looking.blank"; return "shop.bye"; } },
                    hint, nowPizza, nowRegular, nowCash,
                    new TalkAnswer { key = "asis", go = AsIs },
                    other,
                },
            });

            // ---- the estimate ----
            N(new TalkNode
            {
                id = "shop.estimate", sheet = true,
                line = t => ShopTalk.Listed(t.Case).Count == 0 ? "shop.estimate.none" : t.Case.looked ? "shop.estimate" : "shop.known",
                note = t => t.Case.padding.Count > 0 && ShopTalk.Knows(t.s) && ShopTalk.Listed(t.Case).Contains(t.Case.padding[0]) ? "note.padding"
                          : t.Case.claim ? "note.claim" : DealerOnly(t) ? "note.dealeronly" : BodyNote(t) ?? (Body(t) && ShopTalk.Listed(t.Case).Contains(BodyShop.PaintCode) ? ColorNote(t) : null),
                answers = new[]
                {
                    new TalkAnswer
                    {
                        key = "all", when = t => ShopTalk.Listed(t.Case).Count > 1, go = t => Do(t, ShopTalk.Listed(t.Case), null),
                        under = t => t.Case.priced ? MenuKit.Money(ShopTalk.Total(t.s, t.Case, ShopTalk.Listed(t.Case))) : null,
                    },
                    new TalkAnswer
                    {
                        key = "all.one", when = t => ShopTalk.Listed(t.Case).Count == 1, go = t => Do(t, ShopTalk.Listed(t.Case), null),
                        under = t => t.Case.priced ? MenuKit.Money(ShopTalk.Total(t.s, t.Case, ShopTalk.Listed(t.Case))) : null,
                    },
                    new TalkAnswer
                    {
                        key = "urgent", when = t => { int u = ShopTalk.UrgentOf(t.s, t.Case).Count; return u > 0 && u < ShopTalk.Listed(t.Case).Count; },
                        go = t => Do(t, ShopTalk.UrgentOf(t.s, t.Case), null),
                        under = t => t.Case.priced ? MenuKit.Money(ShopTalk.Total(t.s, t.Case, ShopTalk.UrgentOf(t.s, t.Case))) : null,
                    },
                    new TalkAnswer
                    {
                        key = "strike", tag = Mechanic, live = true,
                        when = t => ShopTalk.Knows(t.s) && t.Case.padding.Exists(x => ShopTalk.Listed(t.Case).Contains(x)),
                        go = t => { t.Case.leftOut.AddRange(t.Case.padding); t.say = "shop.strike"; return t.node; },
                    },
                    new TalkAnswer { key = "claim", live = true, spare = 2, when = t => !t.Case.claim && ShopTalk.ClaimOffered(t.s, t.Case), go = t => { t.Case.claim = t.Case.priced = true; t.say = "shop.claim"; return t.node; } },
                    new TalkAnswer { key = "much", live = true, when = t => !t.Case.priced && ShopTalk.Listed(t.Case).Count > 1, go = t => { t.Case.priced = true; t.say = "shop.prices"; return t.node; } },
                    new TalkAnswer { key = "much.one", live = true, when = t => !t.Case.priced && ShopTalk.Listed(t.Case).Count == 1, go = t => { t.Case.priced = true; t.say = "shop.prices.one"; return t.node; } },
                    new TalkAnswer { key = "pick", spare = 3, when = t => t.Case.priced && t.Case.jobs.Count > 1, go = t => "shop.pick" },
                    new TalkAnswer { key = "whatever", when = t => !Body(t) && ShopTalk.Listed(t.Case).Count > 0, go = Whatever },
                    ColorAnswer,
                    new TalkAnswer { key = "paint.only", live = true, spare = 4, words = PaintOnlyWords, when = t => CanPaint(t) && ShopTalk.Listed(t.Case).Exists(j => j != BodyShop.PaintCode), go = t => PaintOnly(t, false) },
                    new TalkAnswer { key = "asis.estimate", go = AsIs },
                },
            });
            // life148: paint on a dent is still a dent. He is told once, with both prices, and it is his car.
            N(new TalkNode
            {
                id = "shop.dents", sheet = true, line = t => "shop.dents", note = ColorNote,
                answers = new[]
                {
                    new TalkAnswer { key = "paint.first", go = t => { t.Case.leftOut.Clear(); return Do(t, ShopTalk.Listed(t.Case), null); }, under = t => MenuKit.Money(ShopTalk.Total(t.s, t.Case, t.Case.jobs)) },
                    new TalkAnswer { key = "pick", when = t => t.Case.jobs.Count > 2, go = t => "shop.pick" },
                    new TalkAnswer { key = "paint.just", go = t => PaintOnly(t, true), under = t => MenuKit.Money(BodyShop.PaintPrice(t.s, t.car)) },
                    ColorAnswer,
                    new TalkAnswer { key = "asis.estimate", go = AsIs },
                },
            });
            N(new TalkNode
            {
                id = "shop.pick", sheet = true, line = t => "shop.pick",
                more = t =>
                {
                    var l = new List<TalkAnswer>();
                    // "do the ones on the list" is always the last; MORE turns the list when the jobs do not all fit
                    int fit = MaxAnswers - 1, n = t.Case.jobs.Count;
                    if (n > fit) fit--;
                    int pages = (n + fit - 1) / fit, first = t.page % pages * fit;
                    for (int i = first; i < n && l.Count < fit; i++)
                    {
                        string code = t.Case.jobs[i];
                        l.Add(new TalkAnswer
                        {
                            key = "job", words = tt => ShopTalk.JobName(tt.car, code), under = tt => tt.Case.leftOut.Contains(code) ? "NO" : "YES  ·  " + MenuKit.Money(ShopTalk.JobPrice(tt.s, tt.Case, code)),
                            go = tt => { if (!tt.Case.leftOut.Remove(code)) tt.Case.leftOut.Add(code); return tt.node; },
                        });
                    }
                    if (pages > 1) l.Add(new TalkAnswer { key = "pick.more", go = tt => { tt.page++; return tt.node; } });
                    return l;
                },
                answers = new[]
                {
                    new TalkAnswer { key = "pick.done", go = t => Do(t, ShopTalk.Listed(t.Case), null), under = t => MenuKit.Money(ShopTalk.Total(t.s, t.Case, ShopTalk.Listed(t.Case))) },
                },
            });
            N(new TalkNode
            {
                id = "shop.engine", sheet = true, line = t => t.car.engineBlown ? "shop.engine" : "shop.engine.worn",
                answers = new[]
                {
                    new TalkAnswer { key = "rebuild", go = t => Engine(t, LifeRules.JobRebuild), under = t => t.Case.priced ? MenuKit.Money(LifeRules.EngineJobPrice(t.car, LifeRules.JobRebuild)) : null },
                    new TalkAnswer { key = "swap", go = t => Engine(t, LifeRules.JobSwap), under = t => t.Case.priced ? MenuKit.Money(LifeRules.EngineJobPrice(t.car, LifeRules.JobSwap)) : null },
                    new TalkAnswer { key = "much", live = true, when = t => !t.Case.priced, go = t => { t.Case.priced = true; t.say = "shop.engine.prices"; return t.node; } },
                    new TalkAnswer { key = "whatever", go = Whatever },
                    new TalkAnswer { key = "asis.estimate", go = AsIs },
                },
            });
            N(new TalkNode
            {
                id = "shop.short", sheet = true, line = t => "shop.short", note = t => ShopTalk.OpenBills(t.s) > 0 ? "note.short" : null,
                answers = new[]
                {
                    new TalkAnswer
                    {
                        key = "urgent", when = t => { var u = ShopTalk.UrgentOf(t.s, t.Case); return u.Count > 0 && u.Count < ShopTalk.Listed(t.Case).Count && !u.Contains("eng") && ShopTalk.GoodForIt(t.s, t.place, ShopTalk.Total(t.s, t.Case, u)); },
                        go = t => Do(t, ShopTalk.UrgentOf(t.s, t.Case), null), under = t => MenuKit.Money(ShopTalk.Total(t.s, t.Case, ShopTalk.UrgentOf(t.s, t.Case))),
                    },
                    new TalkAnswer
                    {
                        key = "afford", when = t => Afford(t).Count > 0, go = t => Do(t, Afford(t), null),
                        under = t => { var l = Afford(t); return (l.Count == 1 ? ShopTalk.JobName(t.car, l[0]) : l.Count + " JOBS") + "  ·  " + MenuKit.Money(ShopTalk.Total(t.s, t.Case, l)); },
                    },
                    new TalkAnswer { key = "claim", live = true, when = t => !t.Case.claim && ShopTalk.ClaimOffered(t.s, t.Case), go = t => { t.Case.claim = t.Case.priced = true; t.say = "shop.claim"; return EstimateNode(t); } },
                    new TalkAnswer { key = "asis.estimate", go = AsIs },
                    new TalkAnswer { key = "think", go = t => null },
                },
            });

            // ---- ordered, on the lift, done ----
            var rushPizza = new TalkAnswer { key = "rush.pizza", tag = Pizza, live = true, when = t => CanRush(t) && !(Body(t) && CanPaintSoon(t)) && Favor(t, () => ShopTalk.Pizza(t.s, t.place)), go = t => Rush(t, Pizza, "shop.rush.pizza"), under = RushWhen };
            var rushStreet = new TalkAnswer { key = "rush.street", tag = Street, live = true, when = t => CanRush(t) && Relations.IsHiddenShop(t.place.id) && Favor(t, () => ShopTalk.Street(t.s)), go = t => Rush(t, Street, "shop.rush.street"), under = RushWhen };
            var rushCash = new TalkAnswer
            {
                key = "rush.cash", tag = Cash, live = true, when = t => CanRush(t) && Money(t, ShopTalk.RushPrice(t.Case)),
                go = t => Rush(t, Cash, "shop.rush.cash"), under = RushWhen,
            };
            var price = new TalkAnswer
            {
                key = "price", tag = Regular, live = true, when = t => t.Case != null && ShopTalk.BillOf(t.Case) > 0 && Favor(t, () => ShopTalk.Regular(t.s, t.place)),
                go = t => { ShopTalk.TakeOff(t.Case); t.say = "shop.price.ok"; return t.node; }, under = t => "10% OFF",
            };
            var track = new TalkAnswer
            {
                key = "track", tag = Track, live = true, when = t => t.Case != null && !Body(t) && t.Case.state == ShopTalk.Working && Favor(t, () => ShopTalk.Track(t.s)),
                go = t => { t.Case.thorough = true; t.Case.deals.Add(ShopTalk.DealTrack); t.say = "shop.track.ok"; return t.node; }, under = t => "THEY CHECK EVERY BOLT",
            };
            // life148: what he does not do goes where it is done: on the truck now, or as soon as he is finished
            var toBody = new TalkAnswer
            {
                key = "tobody", when = t => NotHis(t) && CarWhere.WaitingAt(t.s, t.car), under = t => HomeCalls.TowName + "  ·  " + MenuKit.Money(HomeCalls.TowFee),
                go = t => { t.door = "tow:" + BodyShop.Shop.id; return t.node; },
            };
            var sendOn = new TalkAnswer
            {
                key = "sendon", spare = 1, when = t => NotHis(t) && t.Case != null && t.Case.sendOn == "" && t.Case.state == ShopTalk.Working, under = t => HomeCalls.TowName + "  ·  " + MenuKit.Money(HomeCalls.TowFee),
                go = t => { t.Case.sendOn = BodyShop.Shop.id; t.say = t.machine ? "shop.tape" : "shop.sendon.ok"; return t.node; },
            };
            string FavorNote(Talk t)
            {
                if (t.machine) return null;
                int n = 0;
                foreach (var a in AnswersFor(t)) if (a.tag != null && a.tag != Cash && a.tag != Mechanic) n++;
                return n > 1 ? "note.favor" : null;
            }
            N(new TalkNode { id = "shop.ordered", sheet = true, line = t => "shop.ordered", note = t => Left(t) ?? BodyNote(t) ?? FavorNote(t) ?? "note.bill", answers = new[] { rushPizza, PaintSoon, rushStreet, rushCash, price, track, sendOn, PartsHere, thanks } });
            N(new TalkNode { id = "shop.working", sheet = true, line = t => ShopTalk.BillOf(t.Case) > 0 ? "shop.working" : "shop.working.paid", note = t => Left(t) ?? BodyNote(t) ?? FavorNote(t), answers = new[] { rushPizza, PaintSoon, rushStreet, rushCash, price, track, sendOn, PartsHere, thanks, other } });
            N(new TalkNode
            {
                id = "shop.ready", sheet = true, line = t => ShopTalk.BillOf(t.Case) > 0 ? "shop.ready" : "shop.ready.free",
                note = t => Left(t) ?? (CrashFates.Undrivable(t.car) ? "note.dead" : ShopTalk.BillOf(t.Case) > t.s.money ? "note.plan" : BodyNote(t)),
                answers = new[] { cab, toBody, towHome, price, PartsHere, later, other },
            });
        }

        /// <summary>A job that was asked for and is not being done is never kept quiet.</summary>
        static string Left(Talk t) => t.Case != null && t.Case.dropped.Count > 0 ? "note.dropped" : null;

        static string HintLate(Talk t) { t.say = t.machine ? "shop.tape" : "shop.look.hint"; return "shop.bye"; }

        /// <summary>What he could start on without a look: the faults the player has seen himself.</summary>
        static List<string> Known(Talk t)
        {
            var l = new List<string>();
            if (t.Case == null || t.car == null) return l;
            foreach (var f in t.car.faults) if (f != null && !f.hidden && !l.Contains(f.id)) l.Add(f.id);
            if (LifeRules.EngineJobOffered(t.car)) l.Add("eng");
            return l;
        }

        static List<string> Afford(Talk t)
        {
            var l = new List<string>();
            foreach (var j in ShopTalk.Listed(t.Case))
            {
                if (j == "eng") continue;
                l.Add(j);
                if (!ShopTalk.GoodForIt(t.s, t.place, ShopTalk.Total(t.s, t.Case, l))) l.RemoveAt(l.Count - 1);
            }
            return l;
        }

        static bool DealerOnly(Talk t)
        {
            if (t.place.kind != PlaceKind.Mechanic) return false;
            foreach (var f in t.car.faults) if (f != null && !f.hidden && DamageHomes.DealerOnly(f.id)) return true;
            return false;
        }
    }
}
