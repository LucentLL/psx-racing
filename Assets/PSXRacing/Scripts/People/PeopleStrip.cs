using System.Collections.Generic;
using PSXRacing.City;
using UnityEngine;

namespace PSXRacing.People
{
    // The drag strip in Concord (owner, 2026-12-30: "Yes, add them to the drag strip, car meets and Tony's"): who works there, who races, who watches.
    // The strip stands in a city that comes and goes by tiles, so each of them has a POST and is stood up when its own ground is there: fetched one
    // after the other while the player is still far off, never two in a frame. They go when he has left the grounds.
    // Measures: the strip's own frame (DragSite): s down the track from the start line, t to the driver's right, meters.
    public sealed partial class PeopleLife
    {
        /// <summary>They are fetched from this far off the grounds, and let go this far off; how far one is drawn (a person is 5 pixels there) and how far
        /// before he shows again; the least gap to the ways the cars take there.</summary>
        const float ComeM = 420f, GoneM = 900f, DrawnM = 380f, AgainM = 330f, WayM = 2.0f;

        sealed class Post
        {
            public int id, kind; public float s, t; public Vector2 look; public string role;
            /// <summary>On the front walk of a stand: the t of its front edge, where its floor is measured (behind that a ramp stands in for the rows).</summary>
            public float edge = float.NaN;
            public bool lost; public Person who;
        }
        List<Post> posts; PeopleKit.Coming fetched; Material soles; bool shut; int askAt;

        /// <summary>For the tools: posts of the strip, how many stand, how many found no room.</summary>
        public static (int posts, int stand, int lost) Strip { get { if (me == null || me.posts == null) return default; int a = 0, b = 0; foreach (var p in me.posts) { if (p.who != null) a++; if (p.lost) b++; } return (me.posts.Count, a, b); } }

        /// <summary>One frame. With no strip in this scene: one compare.</summary>
        void StripTick()
        {
            if (!DragStrip.Open) { if (posts != null) StripForget(); return; }
            var g = DragStrip.Site; var cam = Camera.main; if (g == null || cam == null || !PeopleKit.Ready) return;
            var eye = cam.transform.position; var q = g.Strip(eye.x, eye.z); float off = Mathf.Max(Mathf.Max(-590f - q.x, q.x - 860f), Mathf.Max(-215f - q.y, q.y - 110f));
            // (a wet or white track has nobody at it; whoever stands there when the rain comes stays until he is out of sight)
            if (Time.frameCount >= askAt) { askAt = Time.frameCount + 60; shut = off < GoneM && DragWeather.Live(g.World(0f, 0f, 0f)) != DragWeather.Shut.No; }
            if (posts == null) { if (off < ComeM && !shut) posts = StripPosts(g); return; }
            if (off > GoneM) { StripForget(); return; }

            if (Time.frameCount % 8 == 0)
                foreach (var p in posts)
                {
                    if (p.who == null) continue; float d = (p.who.transform.position - eye).magnitude; bool up = p.who.gameObject.activeSelf;
                    if (shut && (!up || d > 150f || !p.who.Skin.isVisible)) { Destroy(p.who.gameObject); p.who = null; continue; }
                    if (up != d < (up ? DrawnM : AgainM)) p.who.gameObject.SetActive(!up);
                }

            if (fetched != null) { if (!fetched.Step(false)) return; fetched = null; }
            if (shut) return;
            Post next = null; float least = float.MaxValue; var w = CityWorld.Active; if (w == null) return;
            foreach (var p in posts)
            {
                if (p.who != null || p.lost) continue; var at = g.World(p.s, p.t, 0f); float d = (new Vector2(at.x, at.z) - new Vector2(eye.x, eye.z)).sqrMagnitude;
                if (d < least && w.TileLive(new Vector2(at.x, at.z))) { least = d; next = p; }
            }
            if (next == null) return;
            // (behind the loading screen there is nobody to notice a long frame)
            if (!PeopleKit.Has(next.id)) { if (!SceneGate.Waiting) { fetched = new PeopleKit.Coming(next.id); return; } PeopleKit.Load(next.id); }
            StandPost(next, g);
        }

        void StandPost(Post p, DragSite g)
        {
            var at = g.World(p.s, p.t, 0f); bool deck = !float.IsNaN(p.edge); float foot = DragTree.Foot(g, p.s, p.t);
            if (deck) { var e = g.World(p.s, p.edge, 0f); foot = DragTree.Foot(g, p.s, p.edge); e.y = foot + 2.2f; at.y = Floor(e, 1.6f, foot + 1.2f); }
            else
            {
                at.y = foot + 0.8f; at.y = Floor(at, 1.6f, foot);
                if (Physics.CheckCapsule(at + Vector3.up * 0.5f, at + Vector3.up * 1.5f, BodyM, ~(1 << 2), QueryTriggerInteraction.Ignore)) { p.lost = true; Debug.Log($"People: no room at the strip for {p.role} {p.id} at s {p.s:0.0}, t {p.t:0.0}"); return; }
            }
            if (soles == null) soles = Shade();
            p.who = Person.Put(root.transform, PeopleKit.Load(p.id), p.kind, at, Quaternion.LookRotation(g.Down * p.look.x + g.Right * p.look.y), DragStrip.MaterialOf(DragSite.Mat.Fascia), soles, RaceHandoff.CalendarDay * 100 + p.id, p.role);
            if (p.who == null) { p.lost = true; return; }
            if (deck) { var s = p.who.transform.Find("Shade"); if (s != null) s.localRotation = Quaternion.identity; }   // (the ramp's slope is not the floor's)
        }

        /// <summary>He has left, or the city goes: everybody, and what they were drawn with.</summary>
        void StripForget()
        {
            if (fetched != null) { fetched.Leave(); fetched = null; }
            if (posts != null) foreach (var p in posts) { if (p.who != null) Destroy(p.who.gameObject); Drop(p.id); }
            posts = null; soles = null; askAt = 0;
        }

        // ---- who stands where ------------------------------------------------------------------------------------------------------------
        /// <summary>The front edges of the two stands (tools/dragstrip/layout.py, STAND).</summary>
        static float WestFront(float s) => s < 52f ? -34.5f - (s + 27f) * 7.5f / 79f : -42f;
        static float EastFront(float s) => s < 51f ? 34.5f + (s + 26f) * 7.3f / 77f : 41.8f;
        /// <summary>The middle of the front walk, behind its rail and before the first bench.</summary>
        const float WalkM = 0.38f;

        static List<Post> StripPosts(DragSite g)
        {
            var l = new List<Post>(); int day = RaceHandoff.CalendarDay;
            void At(int id, int kind, string role, float s, float t, float lookS, float lookT) => l.Add(new Post { id = PeopleCast.Job(id), kind = kind, role = role, s = s, t = t, look = new Vector2(lookS - s, lookT - t) });

            // The ticket hall, on the lawn beside the service road: who waves the cars in, and the deputy.
            At(PeopleCast.Gate, PeopleKit.Stand, "gate", -142.0f, -119.6f, -160f, -127f);
            At(PeopleCast.Deputy, PeopleKit.Fold, "deputy", -139.7f, -118.8f, -158f, -128f);
            // The start: all of them behind the side walls (t 18.5, from s -16 on).
            At(PeopleCast.LaneOfficial, PeopleKit.Hips, "lanes", -13.4f, -20.1f, -34f, -14f);
            At(PeopleCast.Starter, PeopleKit.Stand, "starter", 7.5f, -20.1f, 0f, -4.7f);
            At(PeopleCast.Cleanup, PeopleKit.Talk, "track crew", 24.0f, -20.2f, 25.2f, -20.3f);
            At(PeopleCast.Medic, PeopleKit.Stand, "medic", 25.2f, -20.3f, 24.0f, -20.2f);
            At(PeopleCast.CrewChief, PeopleKit.Fold, "crew chief", 9.0f, 20.2f, 0f, 4.7f);
            // The time slip: beside the booth, where one comes off the track.
            At(PeopleCast.Slips, PeopleKit.Stand, "slips", 820.9f, -43.4f, 823f, -30f);

            // The pits: in the gap between a car and what its driver laid out in the empty stall beside it (DragStrip.Pits.cs).
            var stalls = DragStrip.PitStalls(g); var crew = new[] { PeopleCast.Racers[0], PeopleCast.Crew[0], PeopleCast.Racers[1], PeopleCast.Crew[1], PeopleCast.Crew[2] };
            void Pit(int which, int id, int kind, float across, float back, float lookAcross, float lookBack)
            {
                if (which >= stalls.Count) return; var (s, t, to) = stalls[which]; int aisle = t > -147f ? -1 : 1;
                At(id, kind, "pits", s + to * across, t + aisle * back, s + to * lookAcross, t + aisle * lookBack);
            }
            Pit(0, crew[0], PeopleKit.Talk, 1.42f, 1.95f, 1.42f, 0.80f); Pit(0, crew[1], PeopleKit.Fold, 1.42f, 0.80f, 1.42f, 1.95f);
            Pit(1, crew[2], PeopleKit.Hips, 1.40f, 1.60f, 0.2f, 6.0f);
            Pit(2, crew[3], PeopleKit.Stand, 1.42f, 1.90f, 1.42f, 0.75f); Pit(2, crew[4], PeopleKit.Talk, 1.42f, 0.75f, 1.42f, 1.90f);

            // Who watches: at the rail of the front walk, west and east, close to the start.
            var fans = PeopleCast.Shuffled(PeopleCast.Watching, day * 17 + 5); int next = 0;
            void Fan(bool west, float s, int kind, float lookS, float lookT)
            {
                if (next >= fans.Count) return; float edge = west ? WestFront(s) : EastFront(s), side = west ? -1f : 1f; float t = edge + side * WalkM;
                l.Add(new Post { id = fans[next++], kind = kind, role = "watching", s = s, t = t, edge = edge + side * 0.02f, look = new Vector2(lookS - s, (float.IsNaN(lookT) ? t : lookT) - t) });
            }
            Fan(true, -8.0f, PeopleKit.Fold, 0f, 0f); Fan(true, -6.9f, PeopleKit.Hips, 0f, 0f);
            Fan(true, 10.5f, PeopleKit.Stand, 4f, 0f);
            Fan(true, 22.0f, PeopleKit.Talk, 23.15f, float.NaN); Fan(true, 23.15f, PeopleKit.Stand, 22.0f, float.NaN);
            Fan(false, 6.0f, PeopleKit.Fold, 2f, 0f); Fan(false, 16.5f, PeopleKit.Hips, 30f, 0f);

            // Nobody in a way: the strip's own cars drive these (a point a meter), the player as well; nor in a parked car.
            var parked = new List<Vector2>(); foreach (var c in DragCut.AllParked(g)) parked.Add(g.Strip(c.at.x, c.at.z));
            for (int lane = 0; lane < DragSite.Lanes.Length; lane++)
                foreach (var way in new[] { DragLine.WayIn(lane), DragLine.WayHome(lane), DragRival.WayIn(lane), DragRival.WayHome(lane) })
                    foreach (var p in l) if (!p.lost) for (int i = 0; i + 1 < way.Length; i++) if (OffLine(new Vector2(p.s, p.t), way[i], way[i + 1]) < WayM) { p.lost = true; Debug.Log($"People: {p.role} {p.id} at the strip stood in a way (s {p.s:0.0}, t {p.t:0.0})"); break; }
            foreach (var p in l) foreach (var c in parked) if (Mathf.Abs(c.x - p.s) < 0.95f + BodyM + CarGapM && Mathf.Abs(c.y - p.t) < 2.5f + BodyM + CarGapM) p.lost = true;
            return l;
        }
        static float OffLine(Vector2 p, Vector2 a, Vector2 b) { var d = b - a; float k = d.sqrMagnitude < 1e-6f ? 0f : Mathf.Clamp01(Vector2.Dot(p - a, d) / d.sqrMagnitude); return (a + d * k - p).magnitude; }
    }
}
