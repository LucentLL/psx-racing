using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// A SOLO RUN for the track boards (LifeSim.TrackRecords, owner 2026-12-23), watched in the race scene: whether the
    /// time will count, the clock at a quarter, half and three quarters of the way, and what the HUD says about it.
    /// Added by RaceManager.Start for a run that asked for it (RaceHandoff.RecordRun); nothing at all otherwise.
    ///
    /// A run counts when the whole course was driven. It is lost by
    ///   * a crash: into a wall, a tree, a rail or a car at <see cref="CrashMps"/> or more straight at it, or on its roof
    ///     (leaning on a rail through a bend and a brushed door only cost time);
    ///   * being put back on the road - R, the stuck countdown, the water: every one of them is a
    ///     <see cref="CarController.TeleportTo"/>, so the car's own count of those is the test;
    ///   * leaving road out: progress along the course may not run far ahead of the ground covered. Cutting a corner's
    ///     inside is a few feet and driving; crossing from one leg of a switchback to the next is not. A city run needs
    ///     no such test, its checkpoints are the course and any road between them is allowed.
    ///   * another car or another build under the driver (the test bench can do that on the road): the board is a class's.
    /// Running wide, a rub along a rail or a wet road do not spoil it: they cost time.
    /// </summary>
    public class SoloRun : MonoBehaviour
    {
        public static SoloRun Instance { get; private set; }

        /// <summary>How much road may be missing in one go, metres, and the share of the distance driven that is
        /// forgiven all along (a racing line is shorter than the middle of the road).</summary>
        public const float ShortcutM = 60f, LineShare = 0.15f;
        /// <summary>The speed straight into something that makes it a crash, m/s (11 mph): a rail met at 8 degrees at
        /// 80 mph is just at it, the same rail rubbed at 4 degrees is half.</summary>
        public const float CrashMps = 5f;
        /// <summary>This far from the place the course has him at, and on some other part of the road: he crossed over, and
        /// the course does not follow him there (it looks 100 m round its last place), so there is no finish to come.</summary>
        const float OffCourseM = 60f, OnRoadM = 12f;
        /// <summary>How long a split stays up, seconds.</summary>
        const float SplitSeconds = 3.5f;

        RaceManager rm;
        CarController car;
        CollisionResponder body;
        int teleports, next, sign;
        readonly int[] splits = new int[3];
        float ahead, lastProgress, nextCourse;
        Vector3 lastAt;
        bool rolling;
        string why;
        string flash;
        float flashUntil;

        public static void Attach(RaceManager rm)
        {
            if (!RaceHandoff.RecordRun || rm == null || rm.playerCar == null) return;
            var run = rm.gameObject.AddComponent<SoloRun>();
            run.rm = rm;
            run.car = rm.playerCar;
            run.body = rm.playerCar.GetComponent<CollisionResponder>();
            run.sign = CarSign();
        }

        /// <summary>Everything a car's class comes from (TrackRecords.ClassOf), as the race scene was asked for it.</summary>
        static int CarSign()
        {
            unchecked
            {
                int h = (RaceHandoff.CarSpecId ?? "").GetHashCode();
                h = h * 31 + RaceHandoff.UpPower;
                h = h * 31 + RaceHandoff.UpWeight;
                if (RaceHandoff.UpUnder > 0 || RaceHandoff.CompLimit && RaceHandoff.Supercharged) h = h * 31 + RaceHandoff.UpUnder * 2 + (RaceHandoff.CompLimit ? 1 : 0);
                return h * 31 + (RaceHandoff.Supercharged ? 1 : 0) + (RaceHandoff.TurboKit ? 2 : 0) + (RaceHandoff.TurboOff ? 4 : 0);
            }
        }

        void Awake() { Instance = this; CollisionResponder.HitReported += OnHit; }
        void OnDestroy() { CollisionResponder.HitReported -= OnHit; if (Instance == this) Instance = null; }

        void OnHit(CollisionResponder who, float mps, bool hard, string what)
        {
            if (body == null || who != body || !IsCrash(mps) || rm == null || rm.State != RaceManager.RaceState.Racing || RaceReplay.Playing) return;
            var p = rm.GetProgress(car);
            if (p == null || p.finished) return;   // over the line it is only a dented car
            Lose("CRASHED");
        }

        /// <summary>Is a hit at this closing speed a crash? Pure, for the self-test.</summary>
        public static bool IsCrash(float mps) => mps >= CrashMps;

        /// <summary>Null while the time will count; else why not.</summary>
        public string Lost => why;

        void Lose(string because)
        {
            if (why != null) return;
            why = because;
            Say("<color=#ff7a66>NO TIME: " + because + "</color>", 5f);
            Debug.Log("[SoloRun] does not count: " + because);
        }

        void Say(string s, float seconds) { flash = s; flashUntil = Time.unscaledTime + seconds; }

        /// <summary>What the HUD's notice line says just now (rich text), or null.</summary>
        public string Banner => flash != null && Time.unscaledTime < flashUntil ? flash : null;

        void Update()
        {
            if (rm == null || car == null || RaceReplay.Playing) return;
            var p = rm.GetProgress(car);
            if (p == null || p.finished) return;
            if (p.retired) { Lose("THE CAR CANNOT GO ON"); return; }   // broken on the road: the way home is the tow
            // The race's first step has not been taken yet: on a road with ends the progress still reads 0 with the car on
            // its grid 80 m in, and that first jump is not road left out.
            if (rm.State != RaceManager.RaceState.Racing || p.raceTime <= 0f) { teleports = car.TeleportCount; rolling = false; return; }
            Look(p);
        }

        void Look(RaceManager.CarProgress p)
        {
            Vector3 at = car.transform.position;
            if (CarSign() != sign) Lose("THE CAR WAS CHANGED");
            if (car.TeleportCount != teleports)
            {
                teleports = car.TeleportCount;
                rolling = false;
                Lose("PUT BACK ON THE ROAD");
            }
            if (!rolling) { rolling = true; lastAt = at; lastProgress = p.progress; }
            else if (rm.Checkpoints == null)
            {
                ahead = Missing(ahead, p.progress - lastProgress, Vector3.Distance(at, lastAt));
                lastAt = at;
                lastProgress = p.progress;
                if (ahead > ShortcutM) Lose("PART OF THE ROAD WAS LEFT OUT");
                if (why == null && Time.time >= nextCourse)
                {
                    nextCourse = Time.time + 0.5f;
                    if (OtherLeg(rm.path, at, p.nearestIdx)) Lose("PART OF THE ROAD WAS LEFT OUT");
                }
            }
            if (car.transform.up.y < 0.1f) Lose("CRASHED");   // on its side or its roof
            float f = Fraction(p);
            while (next < 3 && f >= (next + 1) * 0.25f)
            {
                splits[next] = Mathf.RoundToInt(p.raceTime * 1000f);
                Split(next++);
            }
        }

        /// <summary>The road left out so far: what the course gained over the ground covered, forgiven by the line's
        /// share as the car goes on. Pure, for the self-test.</summary>
        public static float Missing(float ahead, float gained, float driven) =>
            Mathf.Max(0f, ahead + gained - driven * (1f + LineShare));

        /// <summary>Is the car on another part of this road than the course has it at?</summary>
        static bool OtherLeg(TrackPath path, Vector3 at, int tracked) =>
            path != null && Vector3.Distance(at, path.GetPoint(tracked)) > OffCourseM &&
            Vector3.Distance(at, path.GetPoint(path.NearestIndex(at))) < OnRoadM;

        /// <summary>How much of the course is behind the car, 0..1.</summary>
        float Fraction(RaceManager.CarProgress p)
        {
            var path = rm.path;
            if (rm.Checkpoints != null) return rm.Checkpoints.RaceFraction(car);
            if (path == null) return 0f;
            if (path.HasEnds) return path.finishIndex > 0 ? p.progress / (path.finishIndex * path.spacing) : 0f;
            if (!p.crossedStartOnce) return 0f;
            float gone = p.progress - path.TotalLength;
            return gone / Mathf.Max(1f, rm.Sprint ? rm.sprintFinishIndex * path.spacing : rm.totalLaps * path.TotalLength);
        }

        void Split(int i)
        {
            var t = RaceHandoff.RunTargetSplits;
            if (why != null || t == null || i >= t.Length || t[i] <= 0) return;
            int d = splits[i] - t[i];
            // Under the time to beat is green and has a minus, over it is red and has a plus, as on a timing screen.
            Say("<color=" + (d <= 0 ? "#7be07b" : "#ff7a66") + ">" + (d <= 0 ? "-" : "+") + LifeSim.TrackRecords.Gap(d) + "</color>", SplitSeconds);
        }

        /// <summary>The position slot's line: the time to beat (there is no position to show).</summary>
        public static string BeatLine(System.Func<float, string> time) =>
            RaceHandoff.RunTargetMs > 0 ? "BEAT " + time(RaceHandoff.RunTargetMs * 0.001f) : "SOLO RUN";

        /// <summary>At the flag, before the result is read: what this run was.</summary>
        public static void Stamp(RaceManager.CarProgress p)
        {
            if (!RaceHandoff.RecordRun || p == null) return;
            var run = Instance;
            if (run != null && p.car == run.car) run.Look(p);
            RaceHandoff.RunClean = run != null && run.why == null;
            RaceHandoff.RunWhy = run != null ? run.why : "NOT TIMED";
            RaceHandoff.RunSplits = run != null ? (int[])run.splits.Clone() : null;
            // A shower can come during the run: what the road is NOW, and only a road that costs grip is worth a mark.
            RaceHandoff.RunRoad = RoadMark(Seasons.RoadWord(Seasons.Now.road));
            // One line with everything the rivals' times are set by (tools/bake_track_pars.py): a person's real runs are the
            // only proof of how quick they ought to be.
            var track = TrackCatalog.At(RaceHandoff.TrackIndex);
            var s = RaceHandoff.RunSplits;
            Debug.Log("[SoloRun] " + (track != null ? track.id : "?") + " " + LifeSim.TrackRecords.ClassNames[Mathf.Clamp(RaceHandoff.RunClass, 0, LifeSim.TrackRecords.Classes - 1)] + " " +
                      LifeSim.TrackRecords.Clock(Mathf.RoundToInt(p.finishTime * 1000f)) + (s != null && s.Length > 2 ? " (" + s[0] + " " + s[1] + " " + s[2] + ")" : "") + ", " +
                      (RaceHandoff.RunClean ? "counts" : "does not count: " + RaceHandoff.RunWhy) + "; " + RaceHandoff.CarSpecId + " power " + RaceHandoff.UpPower + " weight " + RaceHandoff.UpWeight +
                      " brakes " + RaceHandoff.UpBrakes + " suspension " + RaceHandoff.UpSuspension + " tires " + RaceHandoff.UpTires + (RaceHandoff.Supercharged ? " blower" : "") + (RaceHandoff.TurboKit ? " turbo" : "") +
                      "; road " + Seasons.RoadWord(Seasons.Now.road) + "; to beat " + LifeSim.TrackRecords.Clock(RaceHandoff.RunTargetMs) + " " + RaceHandoff.RunTargetName);
        }

        /// <summary>The mark beside a time: nothing for a dry, damp or patchy road.</summary>
        public static string RoadMark(string word) =>
            string.IsNullOrEmpty(word) || word == "DRY" || word == "DAMP" || word == "PATCHY" ? "" : word;

        static string worth, worthOf;
        /// <summary>What the boards at home will say of this time (asked once a finish, the sheet is built every frame).</summary>
        static string Worth(int ms)
        {
            var track = TrackCatalog.At(RaceHandoff.TrackIndex);
            var state = LifeSim.LifeSimManager.State;
            if (track == null || state == null) return "";
            string key = track.id + "|" + RaceHandoff.RunClass + "|" + ms + "|" + state.day;
            if (key != worthOf) { worthOf = key; worth = LifeSim.TrackRecords.Verdict(state, track.id, RaceHandoff.RunClass, ms); }
            return worth;
        }

        /// <summary>The finish sheet: the time, then what it is worth.</summary>
        public static string Sheet(float seconds, System.Func<float, string> time)
        {
            int ms = Mathf.RoundToInt(seconds * 1000f), t = RaceHandoff.RunTargetMs;
            string s = "SOLO RUN\n" + time(seconds);
            if (!RaceHandoff.RunClean)
                return s + "\nDOES NOT COUNT\n" + (string.IsNullOrEmpty(RaceHandoff.RunWhy) ? "" : RaceHandoff.RunWhy);
            string verdict = Worth(ms);
            if (verdict.Length > 0) s += "\n" + verdict;
            if (t <= 0) return s;
            string who = string.IsNullOrEmpty(RaceHandoff.RunTargetName) ? "THE TIME TO BEAT" : RaceHandoff.RunTargetName;
            return s + (ms < t ? "\n" + LifeSim.TrackRecords.Gap(t - ms) + " UNDER " + who : "\n" + LifeSim.TrackRecords.Gap(ms - t) + " OFF " + who) +
                   (string.IsNullOrEmpty(RaceHandoff.RunTargetWhat) ? "" : "\n" + RaceHandoff.RunTargetWhat + "  " + time(t * 0.001f));
        }
    }
}
