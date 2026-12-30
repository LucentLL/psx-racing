using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace PSXRacing
{
    /// <summary>
    /// THE SOUNDTRACK (owner, 2026-12-22: "DnB that builds up over ambient tracks ... the music during downtime,
    /// loading screens, etc can smoothly transition to races without shifting the ambient track layer. It just
    /// adds the DnB over it").
    ///
    /// HOW THE TWO LAYERS STAY TOGETHER. Both files of the track are started for the same moment of the sound
    /// card's own clock (AudioSource.PlayScheduled), at the same place, and neither is ever stopped, moved or
    /// started again while the track plays: from then on ONLY THEIR VOLUMES MOVE. Two clips of the same length
    /// and rate, both looping by themselves, are stepped by the same mixer, so they cannot run apart; that is
    /// checked twice a second all the same (<see cref="CheckLock"/>), and a pair that did come apart is put
    /// together again on the spot.
    ///
    /// THE FADE. AMBIENT + DNB: the ambient file is not touched, the drums' volume goes up and down. AMBIENT +
    /// FULL: FULL has the ambient part in it, at the same place, so the two volumes add up to ONE at every moment
    /// (equal gain) and the ambience neither swells nor dips; the equal-power curve used between different pieces
    /// would lift it by 3 dB half way. Fades start on a bar line of the track.
    ///
    /// A TRACK OF ONE LEVEL (one file) has no second layer: its deck's top source stays empty, the drums' fade goes on
    /// unheard (the next track may have some), and there is nothing to compare or to put together again.
    ///
    /// OVER A SCENE LOAD. This object is never unloaded; its sources are native ones, their sound is in memory
    /// (nothing is read from the disk while it plays), nothing of it runs in managed code on the mixer's thread,
    /// and it does not hear AudioFader's fades, the loading screen's silence or the pause menu's stop: a load
    /// that blocks the game for seconds leaves it playing.
    ///
    /// WHEN: MusicWhen (one table). WHAT: MusicLibrary. A test run is silent like everything else: there the
    /// sources obey the muted listener (see <see cref="Source"/>).
    /// </summary>
    [DefaultExecutionOrder(200)]
    public sealed class MusicPlayer : MonoBehaviour
    {
        public static MusicPlayer Instance { get; private set; }
        /// <summary>PSX_MUSIC=0: no music at all, nothing loaded.</summary>
        public static bool Enabled = System.Environment.GetEnvironmentVariable("PSX_MUSIC") != "0";

        /// <summary>Two files playing as one. Each layer on an object of its own: a filter component works on one
        /// source only.</summary>
        sealed class Deck
        {
            public AudioSource amb, top;
            public AudioLowPassFilter ambLow, topLow;
            public bool busy;
            public int from;        // the sample it starts at
            public double heard;    // realtime it is heard from
            public double zero;     // the clock's time of the file's first sample, as far as it was planned
            public int stretch;     // the stretch of the clock that time belongs to
            public readonly List<double> votes = new List<double>();
        }

        /// <summary>A track that plays: its deck, and the one that takes over where the loop turns (only for a
        /// track that does not simply repeat its whole file).</summary>
        sealed class Play
        {
            public MusicLibrary.Pair pair;
            public MusicTrack track;
            public Deck cur, next;
            public int rate, loopFrom, loopTo;
            public bool native;         // both files loop by themselves
            public bool plan;           // where the loop turns next is still to be planned
            public float gain, goal, perSecond;
            public float played;        // seconds heard
            public float trim = 1f;
            public double quietAt = -1; // realtime its volume came to nothing
        }

        readonly List<Deck> decks = new List<Deck>();
        Play now, old;
        MusicLibrary.Pair coming;
        bool comingForSkip, skipAsked;
        double startAt;                 // realtime at which a planned track change starts its gains
        readonly List<MusicLibrary.Entry> bag = new List<MusicLibrary.Entry>();
        MusicLibrary.Entry resume;
        double resumePos;

        // ---- the drums ----
        float mix, mixPerSecond = 1f;   // 0 ambient .. 1 full, before the curve
        int mixGoal;
        double fadeAt = -1;             // realtime the fade starts
        MusicMoment moment = MusicMoment.Menu;
        float place = 1f;               // the moment's own volume, smoothed
        float muffle;                   // 0 open .. 1 behind the wall
        float onGain = 1f;
        // ---- the duck ----
        float duck = 1f, duckGoal = 1f, duckHold;

        // ---- for the checks and the settings ----
        public static MusicMoment Moment => Instance != null ? Instance.moment : MusicMoment.Menu;
        /// <summary>0 ambient .. 1 full, as heard (after the curve).</summary>
        public static float Drums => Instance != null ? Curve(Instance.mix) : 0f;
        public static MusicTrack Playing => Instance != null && Instance.now != null ? Instance.now.track : null;
        /// <summary>Samples the second layer has been off the first by, the worst seen; 0 is the only right answer.</summary>
        public static int WorstDrift { get; private set; }
        public static int LockChecks { get; private set; }
        public static int Relocks { get; private set; }
        public static System.Action<MusicTrack> Changed;

        const float CrossSeconds = 4f, SkipCrossSeconds = 1.2f, FirstFadeSeconds = 1.5f;
        /// <summary>A track shorter than this is repeated until it has been heard this long.</summary>
        const float LeastSeconds = 150f;
        /// <summary>Never quite 0. (Measured 12-22: the mixer takes a volume under about 0.0003 for 0, and goes on
        /// playing such a source at its true place; this is only the belt to those braces.)</summary>
        const float Floor = 0.00003f;
        /// <summary>The most one frame moves a fade: a scene load of ten seconds holds a fade, it does not jump it.</summary>
        const float StepMax = 0.1f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (!Enabled || Instance != null) return;
            var go = new GameObject("~Music");
            DontDestroyOnLoad(go);
            go.AddComponent<MusicPlayer>();
        }

        void Awake()
        {
            Instance = this;
            WorstDrift = LockChecks = Relocks = 0;
            MusicEar.Make(transform);
            MusicLibrary.Scan();
            MusicLibrary.OfferFolder();
            MusicLibrary.CheckFolders();
            AudioSettings.OnAudioConfigurationChanged += OnDevice;
        }

        void OnDestroy()
        {
            AudioSettings.OnAudioConfigurationChanged -= OnDevice;
            if (Instance == this) Instance = null;
        }

        static double RT => Time.realtimeSinceStartupAsDouble;

        // The sound card's clock (dspTime) STANDS STILL while the game's sounds are paused (AudioListener.pause),
        // though the music plays on, and goes on from the same number afterwards: a time from before a pause names
        // another moment after it. So every pause that ends begins a new stretch of the clock.
        static int stretch;
        static bool paused;
        static double pausedAt;

        static void Clock()
        {
            if (AudioListener.pause == paused) return;
            paused = !paused;
            if (paused) pausedAt = RT; else stretch++;
        }

        /// <summary>Now, on the clock PlayScheduled goes by. Under a pause it is only as good as the frame's time:
        /// good enough to say when something new begins, both layers get the same number.</summary>
        static double Now() => AudioSettings.dspTime + (AudioListener.pause ? RT - (paused ? pausedAt : RT) : 0.0);

        void Update()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, StepMax);
            Clock();
            MusicEar.Watch();
            var was = moment;
            moment = MusicWhen.Now();
            var row = MusicWhen.Of(moment);
            Keys();
            StepTracks();
            StepDrums(row, was, dt);
            StepTurn(now);
            StepTurn(old);
            Levels(row, dt);
            CheckLock();
        }

        // ================= the drums in and out =================

        static float Curve(float x) => x * x * (3f - 2f * x);

        void StepDrums(MusicWhen.Row row, MusicMoment was, float dt)
        {
            int goal = row.level == MusicLevel.Full && MusicPrefs.DnbInRaces ? 1 : 0;
            if (goal != mixGoal)
            {
                mixGoal = goal;
                // the pause menu, and out of it again: at once, and short
                bool quick = row.quick || was == MusicMoment.Paused || now == null;
                double bar = now != null ? now.track.BarSeconds : 0.0;
                float bars = now == null ? 0f : goal == 1 ? now.track.barsIn : now.track.barsOut;
                float secs = quick ? 0.7f : bar > 0.0 ? Mathf.Max(0.03f, (float)(bars * bar)) : goal == 1 ? 2f : 4f;
                double wait = quick || bar <= 0.0 ? 0.0 : now.track.ToNextBar(Position(now));
                fadeAt = RT + wait;
                mixPerSecond = 1f / secs;
            }
            if (mix != mixGoal && RT >= fadeAt) mix = Mathf.MoveTowards(mix, mixGoal, mixPerSecond * dt);
        }

        // ================= the volumes =================

        void Levels(MusicWhen.Row row, float dt)
        {
            float quick = row.quick ? 3f : 1.2f;
            place = Mathf.MoveTowards(place, row.level == MusicLevel.Off ? 0f : row.volume, quick * dt);
            muffle = Mathf.MoveTowards(muffle, row.muffled ? 1f : 0f, 3f * dt);
            onGain = Mathf.MoveTowards(onGain, MusicPrefs.On ? 1f : 0f, 2.5f * dt);
            if (duckHold > 0f) duckHold -= dt; else duckGoal = 1f;
            duck = Mathf.MoveTowards(duck, duckGoal, (duckGoal < duck ? 12f : 0.7f) * dt);
            float all = AudioPrefs.Master * MusicPrefs.Gain * place * onGain * duck;
            // a crash that hurt the driver goes dark and quiet: the music with it
            if (InjuryFx.Active != null) all *= Mathf.Clamp01(MasterOut.Level);
            Volumes(now, all, dt);
            Volumes(old, all, dt);
        }

        void Volumes(Play p, float all, float dt)
        {
            if (p == null) return;
            if (RT >= startAt) p.gain = Mathf.MoveTowards(p.gain, p.goal, p.perSecond * dt);
            p.trim = Mathf.MoveTowards(p.trim, MusicLibrary.Trim(p.pair.entry), 0.5f * dt);
            if (all > 0.001f) p.played += dt;
            // between two pieces: equal power
            float k = Mathf.Min(1f, all * p.trim) * Mathf.Sin(p.gain * Mathf.PI * 0.5f);
            float w = Curve(mix);
            Put(p.cur, k, w, p.pair);
            Put(p.next, k, w, p.pair);
        }

        void Put(Deck d, float k, float w, MusicLibrary.Pair pair)
        {
            if (d == null) return;
            if (pair.one) w = 0f;       // one level: the same everywhere
            d.amb.volume = Mathf.Max(Floor, pair.stem ? k : k * (1f - w)) * TestScale;
            d.top.volume = Mathf.Max(Floor, k * w) * TestScale;
            // log sweep, 22 kHz (nothing is taken away) down to 900 Hz. The filters are never switched on or off:
            // one that is switched on starts from nothing, and that is a click (seen in the recording of 12-22).
            d.ambLow.cutoffFrequency = d.topLow.cutoffFrequency = 22000f * Mathf.Pow(900f / 22000f, muffle);
        }

        /// <summary>The music steps back for a moment: a crash, a voice. Decibels down (6 = half), seconds held.</summary>
        public static void Duck(float db, float hold)
        {
            if (Instance == null) return;
            float g = Mathf.Pow(10f, -Mathf.Abs(db) / 20f);
            Instance.duckGoal = Instance.duckHold > 0f ? Mathf.Min(Instance.duckGoal, g) : g;
            Instance.duckHold = Mathf.Max(Instance.duckHold, hold);
        }

        /// <summary>The player's own car hit something at <paramref name="severity"/> m/s.</summary>
        public static void Crash(float severity)
        {
            if (severity < 2.5f) return;
            Duck(Mathf.Lerp(3f, 9f, Mathf.InverseLerp(2.5f, 14f, severity)), 0.25f);
        }

        // ================= which track =================

        static bool Allowed(MusicTrack t, MusicMoment m) => MusicWhen.IsRace(m) ? t.inRaces : m == MusicMoment.Paused || t.inMenus;

        /// <summary>The next track: all of them once in a new order, never the same twice running.</summary>
        MusicLibrary.Entry Pick()
        {
            for (int round = 0; round < 2; round++)
            {
                for (int i = 0; i < bag.Count; i++)
                {
                    var e = bag[i];
                    if (e.bad != null || !Allowed(e.track, moment) || now != null && now.pair.entry == e) continue;
                    bag.RemoveAt(i);
                    return e;
                }
                if (round == 1) break;
                foreach (var e in MusicLibrary.All) if (!bag.Contains(e) && e.bad == null) bag.Add(e);
                for (int i = bag.Count - 1; i > 0; i--) { int j = Random.Range(0, i + 1); var x = bag[i]; bag[i] = bag[j]; bag[j] = x; }
                // a new evening does not begin with last evening's track
                if (now == null && bag.Count > 1 && bag[0].track.id == PlayerPrefs.GetString(LastKey, "")) { var x = bag[0]; bag.RemoveAt(0); bag.Add(x); }
            }
            return null;
        }

        const string LastKey = "psx.musicLast";

        /// <summary>NEXT TRACK: the key, the pad, the row in the settings.</summary>
        public static void Skip()
        {
            var m = Instance;
            if (m == null || !MusicPrefs.On || m.now == null) return;
            if (m.coming != null) { m.comingForSkip = true; return; }
            m.skipAsked = true;
        }

        public static bool CanSkip => MusicLibrary.All.Count > 1;

        /// <summary>What the TRACK row can write of a title; the help line has the whole of a longer one.</summary>
        const int LabelLength = 24;

        /// <summary>The TRACK row: the title of what plays.</summary>
        public static string TrackLabel()
        {
            var t = Playing;
            if (!MusicPrefs.On) return "-";
            string s = t != null ? t.ShownTitle.ToUpperInvariant() : MusicLibrary.All.Count == 0 ? "NONE YET" : "LOADING";
            return s.Length > LabelLength ? s.Substring(0, LabelLength - 1).TrimEnd() + "\u2026" : s;
        }

        /// <summary>The TRACK row's help. First of all: files in the Music folder that are not played (12-30, the owner:
        /// "I added two tracks ... placeholder is the only option").</summary>
        public static string TrackHelp()
        {
            int n = MusicLibrary.NotUsed.Count;
            string unused = n == 0 ? "" : n == 1 ? "1 file in the Music folder is not used: see CHECK.txt there. " : n + " files in the Music folder are not used: see CHECK.txt there. ";
            var t = Playing;
            string what = t != null && t.ShownTitle.Length > LabelLength ? "What plays now: " + t.ShownTitle + ". " : n > 0 ? "" : "What plays now. ";
            return unused + what + (CanSkip ? "Press for the next track. On the road: N, or right on the pad's cross." : "It is the only track there is.");
        }

        /// <summary>The DRUM &amp; BASS row's help: it cannot do anything for a track of one level, and says so.</summary>
        public static string DrumsHelp()
        {
            if (MusicLibrary.All.Count > 0 && !MusicLibrary.AnyTwoLevels)
                return "It has nothing to do yet: the tracks here have one level and play the same in menus and races.";
            if (Instance != null && Instance.now != null && Instance.now.pair.one)
                return "The track that plays has one level and stays as it is. With the others: drums in races, or calm music everywhere.";
            return "IN RACES: the drums come in over the calm music at the countdown. OFF: calm music everywhere.";
        }

        void Load(MusicLibrary.Entry e)
        {
            coming = new MusicLibrary.Pair();
            StartCoroutine(MusicLibrary.Load(e, coming));
        }

        void StepTracks()
        {
            if (!MusicPrefs.On)
            {
                // off: the sound is dropped, not played at nothing
                if (onGain > 0f) { if (now != null) now.quietAt = -1; return; }
                if (now != null && !Quiet(now)) return;
                Stop(ref now); Stop(ref old);
                if (coming != null && coming.done) { MusicLibrary.Drop(coming); coming = null; }
                return;
            }
            if (old != null && old.gain <= 0f && old.goal <= 0f && RT > startAt && Quiet(old)) Stop(ref old);

            if (coming != null && coming.done && stale) { stale = false; MusicLibrary.Drop(coming); coming = null; }
            if (coming != null && coming.done && coming.error != null)
            {
                Debug.LogWarning("[Music] " + coming.entry.track.id + " is left out: " + coming.error);
                MusicLibrary.LeaveOut(coming.entry, coming.error);
                MusicLibrary.Drop(coming);
                coming = null; resume = null;
            }
            if (now == null)
            {
                if (coming == null) { var e = resume ?? Pick(); if (e != null) Load(e); }
                else if (coming.done && !stale) Begin(coming, FirstFadeSeconds, Now() + 0.15, resume == coming.entry ? resumePos : 0.0);
                return;
            }

            bool allowed = Allowed(now.track, moment), busy = MusicWhen.Busy(moment);
            double left = ToLoopEnd(now);
            float whole = (float)((now.loopTo - now.loopFrom) / (double)now.rate);
            bool due = CanSkip && !busy && now.played >= Mathf.Max(LeastSeconds, whole) - CrossSeconds - 30f;
            if (coming == null)
            {
                if (old != null || !(skipAsked || !allowed || due && left < 30.0)) return;   // (one change at a time)
                comingForSkip = skipAsked;
                skipAsked = false;
                var e = Pick();
                if (e != null) Load(e);
                else if (comingForSkip) MusicCard.Show(now.track);   // nothing to skip to: say what plays
                return;
            }
            if (!coming.done || old != null) return;
            if (comingForSkip || !allowed)
            {
                double wait = 0.12 + now.track.ToNextBar(Position(now) + 0.12);
                Begin(coming, comingForSkip ? SkipCrossSeconds : CrossSeconds, Now() + wait, 0.0);
            }
            else if (!busy && left <= CrossSeconds + 0.3)
            {
                // the old one ends where its loop ends; the new one is in by then
                Begin(coming, (float)System.Math.Max(0.5, System.Math.Min(CrossSeconds, left - 0.1)),
                      Now() + System.Math.Max(0.1, left - CrossSeconds), 0.0);
            }
        }

        /// <summary>The loaded pair starts at the dsp time <paramref name="at"/>, over whatever plays.</summary>
        void Begin(MusicLibrary.Pair pair, float fade, double at, double fromSeconds)
        {
            var t = pair.entry.track;
            var p = new Play { pair = pair, track = t, rate = pair.amb.frequency, trim = MusicLibrary.Trim(pair.entry) };
            int len = pair.one ? pair.amb.samples : Mathf.Min(pair.amb.samples, pair.top.samples);
            t.LoopSamples(len, p.rate, out p.loopFrom, out p.loopTo, pair.soundEnd);
            p.native = p.loopFrom == 0 && p.loopTo == pair.amb.samples && (pair.one || pair.amb.samples == pair.top.samples);
            p.goal = 1f; p.gain = 0f; p.perSecond = 1f / Mathf.Max(0.05f, fade);
            int s0 = Mathf.Clamp((int)(fromSeconds * p.rate), 0, Mathf.Max(0, p.loopTo - p.rate));
            p.cur = StartDeck(p, at, s0);
            if (!p.native) PlanTurn(p, at + (p.loopTo - s0) / (double)p.rate, p.loopFrom);
            if (now != null)
            {
                old = now; old.goal = 0f; old.perSecond = p.perSecond;
            }
            now = p;
            startAt = RT + (at - Now());
            coming = null; comingForSkip = false; resume = null; skipAsked = false;
            if (!MasterOut.Muted) PlayerPrefs.SetString(LastKey, t.id);
            Debug.Log($"[Music] plays: {t.ShownTitle} ({(pair.one ? "one level" : pair.stem ? "ambient + dnb" : "ambient + full")}, {p.rate} Hz, {len} samples, " +
                      $"{(p.native ? "the whole file repeats" : $"repeats {p.loopFrom}..{p.loopTo}")}, loaded in {pair.seconds:0.00} s)");
            Changed?.Invoke(t);
            MusicCard.Show(t);
        }

        /// <summary>A few buffers after its volume came to nothing: the mixer takes a volume up with its next buffer,
        /// and a source stopped before that is cut off where it was - a tick.</summary>
        static bool Quiet(Play p)
        {
            if (p.quietAt < 0) p.quietAt = RT;
            return RT - p.quietAt > 0.12;
        }

        void Stop(ref Play p)
        {
            if (p == null) return;
            Free(p.cur); Free(p.next);
            MusicLibrary.Drop(p.pair);
            p = null;
        }

        // ================= the decks =================

        Deck FreeDeck()
        {
            foreach (var d in decks) if (!d.busy) return d;
            var n = new Deck();
            n.amb = Source("Deck " + (decks.Count + 1) + " ambient", out n.ambLow);
            n.top = Source("Deck " + (decks.Count + 1) + " drums", out n.topLow);
            decks.Add(n);
            return n;
        }

        AudioSource Source(string name, out AudioLowPassFilter low)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var s = go.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.spatialBlend = 0f;
            s.dopplerLevel = 0f;
            s.priority = 0;                      // never given up for a tyre
            s.volume = Floor;
            // the pause menu stops every other sound; the listener's level is AudioFader's (a loading screen holds it
            // at nothing). MASTER is put into the volume here instead. IN A TEST RUN the sources obey the listener,
            // which is held at zero: nothing of the music can be heard.
            s.ignoreListenerPause = true;
            // (unless they are being recorded: MusicTap turns them down itself and lets nothing through)
            s.ignoreListenerVolume = !MasterOut.Muted || Made != null && TestScale < 0.05f;
            // not through the listener's filters: no tunnel echo, no tape, no engine tone shaping on the music
            s.bypassListenerEffects = true;
            s.bypassReverbZones = true;
            SoundMix.RouteStraight(s);
            low = go.AddComponent<AudioLowPassFilter>();        // (a filter needs the source on its object first)
            low.cutoffFrequency = 22000f;
            Made?.Invoke(s);
            return s;
        }

        Deck StartDeck(Play p, double at, int sample)
        {
            var d = FreeDeck();
            d.busy = true; d.from = sample; d.heard = RT + (at - Now());
            d.zero = at - sample / (double)p.rate; d.stretch = stretch; d.votes.Clear();
            d.amb.clip = p.pair.amb; d.top.clip = p.pair.top;
            d.amb.loop = d.top.loop = p.native;
            Put(d, 0f, 0f, p.pair);
            bool two = !p.pair.one;     // (one level: the second source has no clip and is not started)
            d.amb.timeSamples = sample; if (two) d.top.timeSamples = sample;
            d.amb.PlayScheduled(at); if (two) d.top.PlayScheduled(at);
            return d;
        }

        /// <summary>One of the music's own sources (SoundMix keeps them apart).</summary>
        internal static bool Owns(AudioSource s) => Instance != null && s.transform.parent == Instance.transform;

        static void Free(Deck d)
        {
            if (d == null) return;
            d.amb.Stop(); d.top.Stop();
            d.amb.clip = d.top.clip = null;
            d.busy = false;
        }

        /// <summary>At the dsp time <paramref name="at"/> the running deck ends and another goes on from
        /// <paramref name="sample"/>, both to the sample: the loop of a track with a lead-in, or putting a pair
        /// together again.</summary>
        void PlanTurn(Play p, double at, int sample)
        {
            p.next = StartDeck(p, at, sample);
            p.cur.amb.SetScheduledEndTime(at); if (!p.pair.one) p.cur.top.SetScheduledEndTime(at);
        }

        /// <summary>Under a pause a loop that has to be planned by a guess is planned at the latest this long before its end.</summary>
        const float PlanLate = 1.5f;

        void StepTurn(Play p)
        {
            if (p == null) return;
            // (not by the clock: it stands still while the listener is paused, and the music does not)
            if (p.next != null && p.next.amb.timeSamples > p.next.from)
            {
                Free(p.cur);
                p.cur = p.next; p.next = null;
                p.plan = !p.native;
            }
            if (!p.plan || p.cur.amb.timeSamples <= p.cur.from) return;
            // the next one right away, a whole loop ahead: a scene load may hold this up for many seconds. The place
            // comes from when the running deck was planned, not from a look at the clock: exact to the sample.
            if (!Known(p) && (!AudioListener.pause || p.loopTo - p.cur.amb.timeSamples > PlanLate * p.rate)) return;
            p.plan = false;
            double zero = p.cur.stretch == stretch ? p.cur.zero : Now() - p.cur.amb.timeSamples / (double)p.rate;
            PlanTurn(p, zero + p.loopTo / (double)p.rate, p.loopFrom);
        }

        /// <summary>Is the deck's start known on the clock as it runs now? After a pause it is read anew, over a few
        /// frames: the clock and the place step one after the other, a single look can be a buffer off. The most
        /// frequent answer is the true one.</summary>
        static bool Known(Play p)
        {
            var d = p.cur;
            if (d.stretch == stretch) return true;
            if (AudioListener.pause) return false;
            double at; int pos;
            do { at = AudioSettings.dspTime; pos = d.amb.timeSamples; } while (at != AudioSettings.dspTime);
            d.votes.Add(at - pos / (double)p.rate);
            if (d.votes.Count < 15) return false;
            int best = 0; double zero = 0.0;
            foreach (var v in d.votes)
            {
                int n = 0;
                foreach (var u in d.votes) if (System.Math.Abs(u - v) < 0.0005) n++;
                if (n > best) { best = n; zero = v; }
            }
            // a pause takes whole buffers off the clock: that much, and nothing else, may have changed
            AudioSettings.GetDSPBufferSize(out int block, out _);
            double step = block / (double)AudioSettings.outputSampleRate;
            zero = d.zero + System.Math.Round((zero - d.zero) / step) * step;
            d.zero = zero; d.stretch = stretch; d.votes.Clear();
            return true;
        }

        /// <summary>Where the track is, seconds into its file.</summary>
        static double Position(Play p) => p == null ? 0.0 : p.cur.amb.timeSamples / (double)p.rate;

        static double ToLoopEnd(Play p) => (p.loopTo - p.cur.amb.timeSamples) / (double)p.rate;

        // ================= still together? =================

        double lockAt;
        int offRun, silentRun;
        double offSince;

        void CheckLock()
        {
            if (now == null || RT < lockAt || RT < now.cur.heard + 0.3) return;
            lockAt = RT + 0.5;
            var d = now.cur;
            if (!d.amb.isPlaying || !now.pair.one && !d.top.isPlaying)
            {
                if (now.next == null && ++silentRun >= 2) Restart("a layer stopped");
                return;
            }
            silentRun = 0;
            if (now.pair.one) return;               // nothing to lie beside it
            int a = d.amb.timeSamples, b = d.top.timeSamples, a2 = d.amb.timeSamples;
            if (a != a2) return;                    // the mixer stepped between the readings: next time
            LockChecks++;
            int off = b - a;
            // (one layer steps before the other: a look in between is a buffer off, and right again a moment later)
            if (off != 0) lockAt = RT;
            if (now.native)
            {
                int len = now.pair.amb.samples;
                if (off > len / 2) off -= len; else if (off < -len / 2) off += len;
            }
            if (off == 0) { offRun = 0; return; }
            if (offRun++ == 0) offSince = RT;
            if (offRun < 4 || RT - offSince < 0.3) return;      // a look or two is not a drift
            if (Mathf.Abs(off) > Mathf.Abs(WorstDrift)) WorstDrift = off;
            if (now.next != null || AudioListener.pause) return;
            offRun = 0;
            Relocks++;
            Debug.LogWarning("[Music] the layers are " + off + " samples apart: put together again");
            double at = Now() + 0.4;
            int s = a + (int)(0.4 * now.rate);
            if (s >= now.loopTo) s = now.loopFrom + (s - now.loopTo);
            PlanTurn(now, at, s);
        }

        /// <summary>Load it again and go on from where it was (a headphone plugged in takes every sound away).</summary>
        void Restart(string why)
        {
            silentRun = 0;
            if (now == null) return;
            Debug.LogWarning("[Music] started again: " + why);
            var e = now.pair.entry;
            Stop(ref old); Stop(ref now);
            resume = e; resumePos = lastPos;
        }

        double lastPos;
        void LateUpdate() { if (now != null && now.cur.amb.isPlaying) lastPos = Position(now); }

        void OnDevice(bool deviceChanged)
        {
            if (!deviceChanged) return;
            Restart("the sound device changed");
            stale = coming != null;     // what is being loaded was made for the old one
        }
        bool stale;

        // ================= the controls =================

        /// <summary>On the road: N, or RIGHT on the pad's cross. In menus the cross moves the cursor and N is a
        /// letter, so there it is the TRACK row of OPTIONS, AUDIO (keys, pad and touch).</summary>
        void Keys()
        {
            if (PlayerCarInput.Active == null || FocusGuard.Frozen || moment == MusicMoment.Paused || moment == MusicMoment.Replay ||
                moment == MusicMoment.Tape || moment == MusicMoment.Title || DriveSession.ResultsUp || PageUp()) return;
            var kb = Keyboard.current;
            var pad = Gamepad.current;
            if (kb != null && kb.nKey.wasPressedThisFrame || pad != null && pad.dpad.right.wasPressedThisFrame) Skip();
        }

        /// <summary>A page of buttons is up over the drive (a forecourt, a shop): the cross is its cursor.</summary>
        static bool PageUp()
        {
            var es = UnityEngine.EventSystems.EventSystem.current;
            return es != null && es.currentSelectedGameObject != null;
        }

        // ================= for the checks =================

        /// <summary>A source was made (the recording hangs itself on it). Null in the game.</summary>
        public static System.Action<AudioSource> Made;
        public static float TestScale = 1f;

        public static string Describe()
        {
            var m = Instance;
            if (m == null) return "no music";
            if (m.now == null) return m.moment + ": nothing plays";
            var d = m.now.cur;
            return $"{m.moment}: {m.now.track.id} at {Position(m.now):0.00} s, drums {Curve(m.mix):0.00}, amb {d.amb.volume / TestScale:0.000}, top {d.top.volume / TestScale:0.000}, gain {m.now.gain:0.00}" +
                   (m.old != null ? ", old " + m.old.track.id + " " + m.old.gain.ToString("0.00") : "");
        }

        /// <summary>The volumes and places of the deck that plays, for the recording.</summary>
        public static bool Read(out float amb, out float top, out int ambAt, out int topAt)
        {
            amb = top = 0f; ambAt = topAt = -1;
            var m = Instance;
            if (m == null || m.now == null) return false;
            var d = m.now.cur;
            amb = d.amb.volume / TestScale; top = d.top.volume / TestScale; ambAt = d.amb.timeSamples; topAt = d.top.timeSamples;
            return true;
        }
    }
}
