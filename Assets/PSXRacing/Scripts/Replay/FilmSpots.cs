using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// WHERE SOMEBODY FILMS THE RACE (owner, 2026-12-31: "All checkpoints that are recorded must either have a character standing there to record, or a
    /// parked car that is recording ... I don't like the choppy way they are cut that doesn't let the exhaust sound play continuously as the car
    /// approaches and passes"). One list for both outside views of a replay: the race's points (RacePlan), and between two that lie far apart one place
    /// about every <see cref="EveryM"/>. Every place is one a person can stand at, with the road before and behind it in sight; where nobody can stand
    /// there is no camera. Who stands there: People/FilmCrew.cs. In a streamed city a place is judged when its ground is there.
    /// </summary>
    public sealed class FilmSpots
    {
        /// <summary>LAB row "filmers": people behind the replay's cameras, and shots from the approach until the car is well gone. OFF: as before 12-31.</summary>
        public static bool On { get; set; } = System.Environment.GetEnvironmentVariable("PSX_FILMERS") is string v ? v == "1" : PlatformProfile.PC;

        /// <summary>One long shot a camera: at 100 mph seven seconds from one to the next.</summary>
        public const float EveryM = 300f;
        /// <summary>A shot holds the car until it is this far gone, and this long.</summary>
        public const float GoneM = 150f, GoneS = 3.2f;
        /// <summary>... and it begins at least this long before the car is there.</summary>
        public const float ComeM = 150f, ComeS = 3.5f;
        /// <summary>How far an engine is heard by these cameras: it is heard coming and going, not switched on at 90 m.</summary>
        public const float HearM = 340f;

        public sealed class Spot { public RacePoint p; public int point = -1; public bool judged; public readonly List<RacePlan.Lens> lens = new List<RacePlan.Lens>(1); public bool Stands => judged && lens.Count > 0; }
        public readonly List<Spot> spots = new List<Spot>();
        RacePlan plan; TrackPath path;

        static FilmSpots cached; static RacePlan cachedFor;
        public static FilmSpots For(RacePlan plan)
        {
            if (plan == null) return null; if (cached != null && ReferenceEquals(cachedFor, plan)) return cached;
            cachedFor = plan; return cached = new FilmSpots(plan);
        }

        FilmSpots(RacePlan plan)
        {
            this.plan = plan; path = plan.Path; var pts = plan.course.points;
            for (int i = 0; i < pts.Count; i++)
            {
                bool twice = false; foreach (var s in spots) twice |= (s.p.pos - pts[i].pos).sqrMagnitude < 1f;
                if (!twice) spots.Add(new Spot { p = pts[i], point = i });
            }
            if (path == null || path.Count < 8) return;
            // the points in the order of the road, and the long ways between them filled
            foreach (var s in spots) if (s.p.pathIdx < 0) { int k = path.NearestIndex(s.p.pos); if ((path.GetPoint(k) - s.p.pos).sqrMagnitude < 20f * 20f) s.p.pathIdx = k; }
            var on = spots.FindAll(s => s.p.pathIdx >= 0); on.Sort((a, b) => a.p.pathIdx.CompareTo(b.p.pathIdx)); float step = Mathf.Max(0.5f, path.spacing); int n = path.Count, had = on.Count;
            for (int i = 0; i < had; i++)
            {
                int a = on[i].p.pathIdx, b = i + 1 < had ? on[i + 1].p.pathIdx : path.HasEnds ? -1 : on[0].p.pathIdx + n; if (b < 0) break;
                int more = Mathf.RoundToInt((b - a) * step / EveryM) - 1;
                for (int k = 1; k <= more; k++)
                {
                    int at = path.Wrap(a + Mathf.RoundToInt((b - a) * (float)k / (more + 1))); Vector3 h = path.GetTangent(at); h.y = 0f; if (h.sqrMagnitude < 1e-6f) continue;
                    spots.Add(new Spot { p = new RacePoint { kind = RacePoint.Kind.Checkpoint, index = 100 + spots.Count, pos = path.GetPoint(at), heading = h.normalized, halfWidth = Mathf.Max(path.HalfAt(at, 1), path.HalfAt(at, -1)), pathIdx = at, soft = true } });
                }
            }
            spots.Sort((a, b) => a.p.pathIdx.CompareTo(b.p.pathIdx));
        }

        /// <summary>Find where he stands, if the ground is there to say. False: ask again.</summary>
        public bool Judge(Spot s)
        {
            if (s.judged) return true;
            if (s.point >= 0) { if (!plan.Ensure(s.point)) return false; s.lens.AddRange(plan.stations[s.point].lenses); int k = plan.course.points[s.point].pathIdx; if (k >= 0) s.p.pathIdx = k; }
            else if (!plan.Look(ref s.p, s.lens, out _)) return false;
            s.judged = true; return true;
        }

        /// <summary>During the race, as the field comes near (RacePlan.Scout): he stands there before the player can see him arrive.</summary>
        public const float ScoutM = 300f;
        public void Scout(Vector3 car) { foreach (var s in spots) if (!s.judged && (s.p.pos - car).sqrMagnitude < ScoutM * ScoutM) { Judge(s); return; } }   // (one a call: each is some hundred rays)

        /// <summary>The camera for a car at <paramref name="at"/> on the path: the next one whose place stands at least <paramref name="lead"/> meters ahead; -1 when none is known yet.</summary>
        public int Next(int at, float lead)
        {
            int best = -1; float least = float.MaxValue; float step = Mathf.Max(0.5f, path.spacing), lap = path.Count * step;
            for (int i = 0; i < spots.Count; i++)
            {
                var s = spots[i]; if (s.p.pathIdx < 0) continue; float d = (s.p.pathIdx - at) * step; if (!path.HasEnds) d = Mathf.Repeat(d, lap);
                if (d < lead || d >= least) continue; if (!s.judged && d < 700f) Judge(s); if (!s.Stands) continue; least = d; best = i;
            }
            return least < 900f ? best : -1;
        }
    }
}
