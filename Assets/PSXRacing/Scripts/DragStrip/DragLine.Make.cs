using System.Collections;
using System.Collections.Generic;
using PSXRacing.City;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// WHEN THE CARS OF THE LINE ARE MADE (12-29). They were made in every drive through Charlotte, one every 0.4 s from the moment the loading screen went,
    /// his house thirteen miles away or not: eight models read from the disk in his first three seconds on the road. Now:
    ///   far off     nothing is read
    ///   on his way  <see cref="AskM"/> before they can be seen the first model is read beside the game; then the car is put together, a step a frame; then the next
    ///   by the menu behind the black picture, a car a frame, as before
    /// A car stands when the tile of the city under it stands, as the paving does, and not before: it is there as soon as there is ground to see it on.
    /// Further off than any tile can stand (<see cref="SeenM"/>) the whole line rests.
    /// </summary>
    public sealed partial class DragLine
    {
        /// <summary>No tile of the city stands further from the player's car than this, metres (the corner of the ring, and a little).</summary>
        internal static float SeenM { get { var w = CityWorld.Active; return ((w != null ? w.ring : 4) + 1) * CityMeshes.TileSize * 1.5f; } }
        /// <summary>So much earlier they are asked for: 25 s at 120 mph.</summary>
        const float AskM = 1350f;
        /// <summary>How far outside the strip's grounds (no car of the line ever leaves them).</summary>
        static float Off(Vector2 q) => Mathf.Max(Mathf.Max(-600f - q.x, q.x - 1165f), Mathf.Abs(q.y) - 240f);

        IEnumerator making; static string doing = "";
        /// <summary>For the tools: what is being made now.</summary>
        public static string Doing => Filling && Active.making != null ? doing : ""; double madeMs, longMs; string longest = "";
        readonly List<ResourceRequest> kept = new List<ResourceRequest>();

        /// <summary>Every frame until they are all there.</summary>
        void Make()
        {
            if (run.rival == null) return; if (me == null) { me = run.Player; smoke = run.rival.GetComponent<TireSmoke>(); }
            bool seat = RaceHandoff.DragSeat != 0; var p = me.transform.position; float off = Off(site.Strip(p.x, p.z));
            if (making == null) { if (!seat && off > SeenM + AskM) return; making = MakeAll(); }
            // (the drive begins right here, and no black picture follows the loading screen: all of them behind it)
            int cars = Loading && !seat && off < SeenM ? Pairs * 2 : 1;
            for (bool on = true; on && cars > 0; cars--)
                do
                {
                    int n = made; var clock = DragPace.Begin(); on = making.MoveNext(); double ms = DragPace.End(doing, clock); madeMs += ms; if (!Dark && ms > longMs) { longMs = ms; longest = doing; }
                    if (on && made != n && made < Pairs * 2) break;
                }
                while (on && Dark);
        }
        /// <summary>Behind the loading screen, or behind the black picture at the start of a visit: whole cars, read at once.</summary>
        bool Dark => Loading || run.Cutting && RaceHandoff.DragSeat != 0;

        /// <summary>The scene has only just come (RESTART in the pause menu has no loading screen: it is one long frame).</summary>
        static bool Loading => SceneGate.Waiting || Time.timeSinceLevelLoad < 0.5f;

        IEnumerator MakeAll()
        {
            doing = "who comes";
            specs = new List<CarSpec>(); var ev = run.meet; int most = 14;
            if (ev != null) { foreach (var x in ev.Cars) if (x != null && x != run.rival.spec && !specs.Contains(x) && specs.Count < Pairs * 2) specs.Add(x); most = Mathf.Max(0, Pairs * 2 - specs.Count); }   // (at an event the other racers stand in the line, and whoever else is there)
            if (most > 0) foreach (var s in DragField.Draw(me, most, dice.Next(9999))) if (s != null && s.hp > 0 && s.kg > 0 && s != run.rival.spec) specs.Add(s);
            specs.Sort((a, b) => (a.hp / (float)a.kg).CompareTo(b.hp / (float)b.kg));   // (neighbours race each other)
            while (made < Pairs * 2)
            {
                if (specs.Count < 2) { Debug.LogWarning("[DragLine] no cars for the line"); enabled = false; yield break; }
                yield return null; int k = made; var spec = specs[Mathf.Min(specs.Count - 1, (int)((k + 0.5f) * specs.Count / (Pairs * 2f)))];
                if (!Dark) { var read = Read(CarModelLibrary.KeyFor(spec)); while (!Dark && read.MoveNext()) yield return null; }
                { string key = CarModelLibrary.KeyFor(spec); var put = CarModelLibrary.LoadInSteps(key); doing = "the sheets of the model " + key; while (put.MoveNext()) yield return null; }
                Shown c = null; var build = Shown.Make(spec, k * 7 + 3, transform, x => c = x); while (build.MoveNext()) yield return null;
                kept.Clear(); if (c == null) { specs.Remove(spec); continue; }
                Duo duo; if (k % 2 == 0) duos.Add(duo = new Duo()); else duo = duos[duos.Count - 1];
                duo.car[k % 2] = c; c.Put(site, home[k % 2], home[k % 2].Length - 1 - (k / 2) * Gap); EngineVoiceLibrary.Request(EngineVoiceLibrary.Canonical(spec.engineFamily), EngineVoiceLibrary.Set.Exterior);
                if (made == Pairs * 2 - 1)
                {
                    // (the last one is out on the return road when he comes: the first look already moves)
                    order.Clear(); for (int i = 0; i < Pairs - 1; i++) { order.Add(duos[i]); duos[i].Now(Step.Line); } var far = duos[Pairs - 1]; far.Now(Step.Home); far.side = 0; for (int i = 0; i < 2; i++) far.car[i].Put(site, home[i], 1000f + 14f * i);
                    int sets = 0; foreach (var d in duos) foreach (var x in d.car) if (x.HasOneSet) sets++; var p = me.transform.position;
                    Debug.Log($"[DragLine] 8 cars in the line in {madeMs:0} ms ({sets} with one set of wheels for far off), he is {Off(site.Strip(p.x, p.z)):0} m from the grounds; {(longMs > 0 ? $"the longest step on the road {longMs:0.0} ms: {longest}" : "all of it behind the screen")}: "
                              + string.Join(", ", duos.ConvertAll(d => d.car[0].spec.id + " / " + d.car[1].spec.id)));
                }
                made++;
            }
        }

        /// <summary>What a model will ask for when it is put together, read beside the game: the model, its masks, its HD sheets.</summary>
        IEnumerator Read(string key)
        {
            kept.Clear();
            foreach (var (what, path) in new[] { ("the model", CarModelLibrary.ResourceDir + key), ("the mask", CarMatMask.ResourceDir + key + CarMatMask.Suffix), ("the lamp map", CarLights.LampMapDir + "/" + key + CarLights.LampMapSuffix) })
            {
                doing = "asking for " + what + " of " + key; var q = kept.Count == 0 ? Resources.LoadAsync<GameObject>(path) : Resources.LoadAsync<Texture2D>(path); kept.Add(q); yield return null;
                doing = "reading " + what + " of " + key; while (!q.isDone) yield return null;
            }
            var go = kept[0].asset as GameObject; var def = go != null ? go.GetComponent<CarModelDef>() : null; doing = "the sheets of " + key;
            while (!CarHD.Ahead(def)) yield return null;
        }

        bool turning;
        /// <summary>Every frame: each car goes with the tile under it, one a frame. away: the whole line rests, and he is out of it.</summary>
        void Stand()
        {
            var w = CityWorld.Active; if (w == null) return; var p = me.transform.position; bool away = Off(site.Strip(p.x, p.z)) > SeenM + (asleep ? 0f : 60f) || quiet;
            if (!away) woken = true;
            if (away && !asleep) { order.Remove(his); greeted = false; homeward = false; holdLeft = HoldS; } asleep = away; turning = false; bool done = false;
            // (first whoever has ground and is not seen yet)
            for (int pass = 0; pass < 2 && !done; pass++) foreach (var d in duos) foreach (var c in d.car)
            {
                int to = away ? 0 : Stands(w, c) ? Shown.Up : 2; if (c.up == to) continue; turning = true; if (done || pass == 0 && !(c.up == 2 && to == Shown.Up)) continue; done = true;
                var clock = DragPace.Begin(); c.Turn(to, site); DragPace.End("a car of the line " + (c.up <= to && to > 0 ? "woken, " : "put to sleep, ") + c.up, clock);
            }
        }
        /// <summary>The weather had shut the strip when he came: nobody of the line is here. They are back once it runs again and he is far enough off not to see them come.</summary>
        bool quiet, woken;
        void Quiet()
        {
            if (Shut) { if (!quiet && (asleep || !woken)) quiet = true; return; }
            if (!quiet || run.Player == null) return; var p = run.Player.transform.position; if (Off(site.Strip(p.x, p.z)) > 200f) quiet = false; else if (made >= Pairs * 2) FromTheRoad(p);
        }
        /// <summary>He has waited here until it was dry (12-31: nobody came back before he had left the grounds, and without a line he was never told that it is his turn): the pairs come up
        /// the return road, as after a run: all by the left one, which lies beside and behind who stands in the rows (the right one crosses his picture). Only while he sees none of the places where they begin.</summary>
        void FromTheRoad(Vector3 his0)
        {
            float From(int k, int i) => 330f + 200f * k + 14f * i;
            for (int k = 0; k < Pairs; k++) for (int i = 0; i < 2; i++) { var w = home[i]; var q = w[Mathf.Max(0, w.Length - 1 - (int)From(k, i))]; var at = site.World(q.x, q.y, his0.y); if ((at - his0).sqrMagnitude < 80f * 80f || !DragRun.Unseen(at)) return; }
            order.Clear(); for (int k = 0; k < Pairs; k++) { duos[k].side = 0; Send(duos[k], From(k, 0)); } sinceCall = 0f; quiet = false; var h = site.Strip(his0.x, his0.z); greeted = true; if (!(h.x > -64f && h.x < -44f && h.y > -108f && h.y < -54f) && run.lane < 0) run.Say("THE TRACK IS DRY: RUNS GO ON\nGET IN LINE BY THE TOWER, OR TAKE A FREE LANE", 6f); Debug.Log("[DragLine] it is dry and he is still here: the pairs come up the return road");
        }
        /// <summary>What the sign ahead of the line says while the strip is shut; "" = it is the line's again.</summary>
        internal static void Bulbs(string s) { var l = Active; if (l == null) return; l.sign.Post(s); l.signT = 0f; }
        bool Stands(CityWorld w, Shown c) { var q = c.Here; var p = site.World(q.x, q.y, 0f); return w.TileLive(new Vector2(p.x, p.z)); }
        /// <summary>For the tools: true = the line as it was before 12-30 (nobody lets anybody in where the ways home meet).</summary>
        internal static bool ToolOldOrder;
        /// <summary>For the tools: nobody waits, two pairs come home at once, one from each side, so many metres from the front; the other two are far off. Returns the two.</summary>
        internal Duo[] ToolTwoHome(float left, float right)
        {
            foreach (var d in duos) foreach (var c in d.car) foreach (var e in duos) foreach (var o in e.car) if (c != o && c.Box != null && o.Box != null) Physics.IgnoreCollision(c.Box, o.Box, !ToolOldOrder);
            order.Clear(); var two = new[] { duos[0], duos[1] }; for (int k = 0; k < duos.Count; k++) { duos[k].side = k & 1; Send(duos[k], k == 0 ? left : k == 1 ? right : 700f + 500f * (k - 2)); } sinceCall = 0f; return two;
        }
        /// <summary>For the tools: who stands where, and what the front of the line waits for.</summary>
        public static string Tell()
        {
            var l = Active; if (l == null) return "no line"; string s = $"asleep {l.asleep} quiet {l.quiet} shut {l.Shut} works {l.isActiveAndEnabled}, his run {l.run.phase} lane {l.run.lane}, other car {(l.run.rival != null ? l.run.rival.job + " lane " + l.run.rival.lane + " on track " + l.run.rival.OnTrack : "none")}, last call {l.sinceCall:0} s ago, sides {l.Box(0)}/{l.HisSide(0)} {l.Box(1)}/{l.HisSide(1)}, order ";
            foreach (var d in l.order) s += d.player ? "HE " : l.duos.IndexOf(d) + " "; for (int k = 0; k < l.duos.Count; k++) { var d = l.duos[k]; s += $"| {k}: {d.step} {d.t:0} s side {d.side} left {d.car[0].Left:0.0}/{d.car[1].Left:0.0} v {d.car[0].v:0.0}/{d.car[1].v:0.0} loose {d.car[0].loose}/{d.car[1].loose} up {d.car[0].up}/{d.car[1].up} tree {d.clock.Running}"; }
            return s;
        }
        /// <summary>For the tools: the line is as it will be (made, and awake if he is near).</summary>
        public static bool Settled => Active == null || !Active.isActiveAndEnabled || !Filling && !Active.turning;
        /// <summary>For the tools: how near the player's car is to ground of the strip that stands without the car that belongs on it (metres; far = none).</summary>
        public static float MissingAt()
        {
            var l = Active; var w = CityWorld.Active; float near = 1e9f; if (l == null || !l.isActiveAndEnabled || w == null || l.run.Player == null) return near; var p = l.run.Player.transform.position;
            void One(Vector2 q) { var g = l.site.World(q.x, q.y, 0f); if (w.TileLive(new Vector2(g.x, g.z))) near = Mathf.Min(near, new Vector2(g.x - p.x, g.z - p.z).magnitude); }
            if (Filling) One(new Vector2(Rows[0], Front)); else foreach (var d in l.duos) foreach (var c in d.car) if (!c.Seen) One(c.Here);
            var his = l.run.rival; if (his == null || !his.gameObject.activeSelf) One(DragRival.WaitAt); return near;
        }
    }

    /// <summary>What the strip does on the main thread while he drives (nothing behind the loading screen counts): every step has its name and its time.
    /// In the editor also the thread's own time beside the clock's: on a busy machine a step is interrupted for longer than it takes.</summary>
    public static class DragPace
    {
        public struct Step { public string what; public double ms, own; }
        public static readonly List<Step> All = new List<Step>();
        public static void Reset() => All.Clear();
        /// <summary>For the tools: what the strip's scripts take in all, by name (off in the game).</summary>
        public static bool Watching; public static readonly Dictionary<string, double> Took = new Dictionary<string, double>();
        public static void Run(string who, System.Action what) { if (!Watching) { what(); return; } double o = Own; what(); Took.TryGetValue(who, out double t); Took[who] = t + Own - o; }
        public struct Mark { internal long wall; internal double own; }
        public static Mark Begin() => new Mark { wall = System.Diagnostics.Stopwatch.GetTimestamp(), own = Own };
        public static double End(string what, Mark m)
        {
            double ms = (System.Diagnostics.Stopwatch.GetTimestamp() - m.wall) * 1000.0 / System.Diagnostics.Stopwatch.Frequency, own = Own - m.own;
            if (!SceneGate.Waiting && All.Count < 4000) All.Add(new Step { what = what, ms = ms, own = own }); return ms;
        }
#if UNITY_EDITOR_WIN
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern System.IntPtr GetCurrentThread();
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool QueryThreadCycleTime(System.IntPtr thread, out ulong cycles);
        static double rate;
        /// <summary>The main thread's own time, ms (the longest of twelve short looks at the clock gives the rate: the one nobody interrupted).</summary>
        public static double Own
        {
            get
            {
                if (rate == 0)
                    for (int k = 0; k < 12; k++)
                    {
                        QueryThreadCycleTime(GetCurrentThread(), out ulong a); long w = System.Diagnostics.Stopwatch.GetTimestamp(); double t; do t = (System.Diagnostics.Stopwatch.GetTimestamp() - w) * 1000.0 / System.Diagnostics.Stopwatch.Frequency; while (t < 3.0);
                        QueryThreadCycleTime(GetCurrentThread(), out ulong b); rate = System.Math.Max(rate, (b - a) / t);
                    }
                QueryThreadCycleTime(GetCurrentThread(), out ulong now); return now / rate;
            }
        }
#else
        public static double Own => 0;
#endif
    }

    /// <summary>Who may come to the strip: the cars the game lines up round his (RacerPool.BuiltInField, the same rule). That asks every car of the catalog which
    /// shell it wears, a quarter of a second in the editor: asked once for each car he drives, behind the loading screen (the other lane's car needs it there), and kept.</summary>
    static class DragField
    {
        static string of; static List<CarSpec> near; static List<string> shell;
        public static CarSpec Mine(CarController p) => p.activeSpec != null && !string.IsNullOrEmpty(p.activeSpec.id) ? p.activeSpec : CarCatalog.Get(RaceHandoff.CarSpecId);
        public static List<CarSpec> Draw(CarController p, int count, int seed)
        {
            var res = new List<CarSpec>(); if (!CarCatalog.Ready) return res; var mine = Mine(p); string key = (mine != null ? mine.id : "") + (CarModelLibrary.CarsOwnOn ? "" : " old");
            if (of != key || near == null)
            {
                float cap = mine != null && mine.topSpeedMps > 1f ? mine.topSpeedMps * 1.15f : float.MaxValue; var not = new HashSet<string>(); if (mine != null) not.Add(mine.id);
                near = RacerPool.NearestByPrice(mine != null && mine.price > 0 ? mine.price : 30000, cap, 28, not); shell = near.ConvertAll(c => CarModelLibrary.KeyFor(c)); of = key;
            }
            // (without putting back, each in a shell of his own as long as there is one)
            var left = new List<int>(); for (int i = 0; i < near.Count && i < Mathf.Max(count * 2, count + 4); i++) left.Add(i); var worn = new HashSet<string>(); var rng = new System.Random(seed); var fresh = new List<int>();
            while (res.Count < count && left.Count > 0)
            {
                fresh.Clear(); for (int i = 0; i < left.Count; i++) if (!worn.Contains(shell[left[i]])) fresh.Add(i);
                int k = fresh.Count > 0 ? fresh[rng.Next(fresh.Count)] : rng.Next(left.Count), c = left[k]; left.RemoveAt(k); worn.Add(shell[c]); res.Add(near[c]);
            }
            return res;
        }
    }
}
