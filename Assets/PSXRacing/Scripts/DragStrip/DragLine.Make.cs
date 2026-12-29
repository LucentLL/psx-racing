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
    /// Beyond <see cref="SeenM"/> the city draws nothing (the far plane): there they are switched off, a car a frame, and on again before he can see one.
    /// </summary>
    public sealed partial class DragLine
    {
        /// <summary>Further than anything of the city is drawn from the player's car, metres: the ring of tiles, and what the camera hangs back.</summary>
        internal static float SeenM { get { var w = CityWorld.Active; return (w != null ? w.ring : 4) * CityMeshes.TileSize + 40f; } }
        /// <summary>So much earlier they are asked for: 25 s at 120 mph.</summary>
        const float AskM = 1350f;
        /// <summary>How far outside the strip's grounds (no car of the line ever leaves them).</summary>
        static float Off(Vector2 q) => Mathf.Max(Mathf.Max(-600f - q.x, q.x - 1165f), Mathf.Abs(q.y) - 240f);

        IEnumerator making; static string doing = ""; double madeMs, longMs; string longest = "";
        readonly List<ResourceRequest> kept = new List<ResourceRequest>();

        /// <summary>Every frame until they are all there.</summary>
        void Make()
        {
            if (run.rival == null) return; if (me == null) { me = run.Player; smoke = run.rival.GetComponent<TireSmoke>(); }
            bool seat = RaceHandoff.DragSeat != 0; var p = me.transform.position; float off = Off(site.Strip(p.x, p.z));
            if (making == null) { if (!seat && off > SeenM + AskM) return; making = MakeAll(); }
            // (the drive begins right here, and no black picture follows the loading screen: all of them behind it)
            int cars = SceneGate.Waiting && !seat && off < SeenM ? Pairs * 2 : 1;
            for (bool on = true; on && cars > 0; cars--)
                do
                {
                    int n = made; var clock = System.Diagnostics.Stopwatch.StartNew(); on = making.MoveNext(); double ms = clock.Elapsed.TotalMilliseconds; madeMs += ms;
                    if (!Dark) { DragPace.Note(doing, ms); if (ms > longMs) { longMs = ms; longest = doing; } }
                    if (on && made != n && made < Pairs * 2) break;
                }
                while (on && Dark);
        }
        /// <summary>Behind the loading screen, or behind the black picture at the start of a visit: whole cars, read at once.</summary>
        bool Dark => SceneGate.Waiting || run.Cutting && RaceHandoff.DragSeat != 0;

        IEnumerator MakeAll()
        {
            doing = "who comes";
            var mine = me.activeSpec != null && !string.IsNullOrEmpty(me.activeSpec.id) ? me.activeSpec : CarCatalog.Get(RaceHandoff.CarSpecId); specs = new List<CarSpec>();
            foreach (var s in RacerPool.BuiltInField(mine, 14, dice.Next(9999))) if (s != null && s.hp > 0 && s.kg > 0 && s != run.rival.spec && CarModelLibrary.RaceLegal(s)) specs.Add(s);
            specs.Sort((a, b) => (a.hp / (float)a.kg).CompareTo(b.hp / (float)b.kg));   // (neighbours race each other)
            while (made < Pairs * 2)
            {
                if (specs.Count < 2) { Debug.LogWarning("[DragLine] no cars for the line"); enabled = false; yield break; }
                yield return null; int k = made; var spec = specs[Mathf.Min(specs.Count - 1, (int)((k + 0.5f) * specs.Count / (Pairs * 2f)))];
                if (!Dark) { var read = Read(CarModelLibrary.KeyFor(spec)); while (!Dark && read.MoveNext()) yield return null; }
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
            doing = "asking for " + key; kept.Clear();
            kept.Add(Resources.LoadAsync<GameObject>(CarModelLibrary.ResourceDir + key)); kept.Add(Resources.LoadAsync<Texture2D>(CarMatMask.ResourceDir + key + CarMatMask.Suffix)); kept.Add(Resources.LoadAsync<Texture2D>(CarLights.LampMapDir + "/" + key + CarLights.LampMapSuffix));
            foreach (var r in kept) while (!r.isDone) { yield return null; doing = "reading " + key; }
            var go = kept[0].asset as GameObject; var def = go != null ? go.GetComponent<CarModelDef>() : null; doing = "the sheets of " + key;
            while (!CarHD.Ahead(def)) yield return null;
        }

        int turnedAt; bool turning;
        /// <summary>They go to sleep when nobody can see them any more, and wake before he can: a car a frame. True while that goes on.</summary>
        bool Turned(bool away)
        {
            turning = away != asleep; if (!turning) return false; if (turnedAt == Time.frameCount) return true;
            foreach (var d in duos) foreach (var c in d.car) if (c.go.activeSelf == away)
            {
                var clock = System.Diagnostics.Stopwatch.StartNew(); if (away) c.Mute(); c.go.SetActive(!away); turnedAt = Time.frameCount; DragPace.Note(away ? "a car of the line put to sleep" : "a car of the line woken", clock.Elapsed.TotalMilliseconds); return true;
            }
            asleep = away; turning = false; if (away) { order.Remove(his); greeted = false; homeward = false; holdLeft = HoldS; }
            return false;
        }
        /// <summary>For the tools: the line is as it will be (made, and awake if he is near).</summary>
        public static bool Settled => Active == null || !Active.isActiveAndEnabled || !Filling && !Active.turning;
        /// <summary>For the tools: a car of the line is missing or switched off.</summary>
        public static bool Missing => Active != null && Active.isActiveAndEnabled && (Filling || Active.asleep || Active.turning);
    }

    /// <summary>What the strip does on the main thread while he drives (nothing behind the loading screen counts): every step has its name and its time.</summary>
    public static class DragPace
    {
        public static double WorstMs { get; private set; }
        public static string Worst { get; private set; } = "";
        public static int Steps { get; private set; }
        public static double SumMs { get; private set; }
        public static void Reset() { WorstMs = SumMs = 0; Worst = ""; Steps = 0; }
        public static void Note(string what, double ms) { if (SceneGate.Waiting) return; Steps++; SumMs += ms; if (ms > WorstMs) { WorstMs = ms; Worst = what; } }
    }
}
