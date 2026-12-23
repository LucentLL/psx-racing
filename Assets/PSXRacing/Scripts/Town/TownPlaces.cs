using System.Collections.Generic;
using UnityEngine;
using PSXRacing.LifeSim;
using PSXRacing.OnFoot;

namespace PSXRacing.Town
{
    /// <summary>
    /// WHAT THE PLACE IS CALLED where a walker stands in the town, for the on-foot header. It said FORECOURT in the
    /// player's own street: one word baked for a map with a dozen places on it.
    ///
    /// Nothing is listed here by hand. The places are the ones the scene already has: the shops' own volumes and doors
    /// (<see cref="TownVenue.TitleOf"/>), the cars on their lots, the meet's stalls, the pumps, the neighbours' doors and
    /// the roads the HUD's map is drawn from (<see cref="TownWorld.roadPoints"/>). The nearest one within its reach
    /// gives the name; on the main street, or away from all of them, it is the town's own (CityMode.VenueName, what the
    /// HUD says at the wheel).
    ///
    /// Made once a scene; ForecourtMode asks again only after a few steps.
    /// </summary>
    public sealed class TownPlaces
    {
        /// <summary>How far from the nearest thing on it a lot still is that lot: the backs of the shops, the kerb.</summary>
        const float LotM = 22f;
        /// <summary>The same for your street: a plot runs this far back from the road (the builder's NbHalfWidth is 58).</summary>
        const float StreetM = 60f;
        /// <summary>Half of the main street's tarmac.</summary>
        const float RoadHalfM = 5.5f;

        struct Spot
        {
            public string name;
            public Vector2 a, b;        // a line, or a point (a = b) ...
            public Vector2 half;        // ... or a box about a
            public float reach;
        }

        readonly List<Spot> spots = new List<Spot>();
        readonly List<Spot> mainStreet = new List<Spot>();
        readonly string town;

        /// <param name="forecourt">The word for a filling station's.</param>
        public TownPlaces(TownWorld world, string town, string forecourt)
        {
            this.town = town;
            foreach (var v in Object.FindObjectsByType<TownVenue>())
                if (v.kind != TownVenue.Kind.Depart && v.TryGetComponent<Collider>(out var box))
                    Box(v.kind == TownVenue.Kind.Home ? TownLayout.StreetName : v.Title, box.bounds,
                        v.kind == TownVenue.Kind.Home ? StreetM : LotM);
            foreach (var p in GasPump.All) if (p != null) Point(forecourt, p.transform);
            foreach (var d in StoreDoor.All) if (d != null) Point(forecourt, d.transform);
            if (world == null) return;

            Points(TownVenue.TitleOf(TownVenue.Kind.Dealer), world.dealerSpots);
            Point(TownVenue.TitleOf(TownVenue.Kind.Dealer), world.dealerDoor);
            Points(TownVenue.TitleOf(TownVenue.Kind.Junkyard), world.yardSpots);
            Point(TownVenue.TitleOf(TownVenue.Kind.Junkyard), world.yardGate);
            Points(TownVenue.TitleOf(TownVenue.Kind.Pizzeria), world.pizzaHooks);
            Point(TownVenue.TitleOf(TownVenue.Kind.Mechanic), world.mechanicDoor);
            Point(TownVenue.TitleOf(TownVenue.Kind.PaintShop), world.paintDoor);
            Points(CarMeets.PlaceName, world.meetSpots);
            Point(CarMeets.PlaceName, world.meetSign);
            Points(TownLayout.StreetName, world.dropDoors, StreetM);
            Point(TownLayout.StreetName, world.homeDoor, StreetM);

            // the map's roads: the main street with the road in as the first line, then your street and its turning
            // head (PSXRacingBuilder.HomeEndRoads)
            for (int run = 0, at = 0; run < world.roadRuns.Length; at += world.roadRuns[run], run++)
                for (int i = at + 1; i < at + world.roadRuns[run] && i < world.roadPoints.Length; i++)
                {
                    var line = new Spot { name = run == 0 ? town : TownLayout.StreetName, a = world.roadPoints[i - 1], b = world.roadPoints[i], reach = run == 0 ? RoadHalfM : StreetM };
                    (run == 0 ? mainStreet : spots).Add(line);
                }
        }

        void Points(string name, Transform[] at, float reach = LotM)
        {
            if (at != null) foreach (var t in at) Point(name, t, reach);
        }

        void Point(string name, Transform t, float reach = LotM)
        {
            if (t == null) return;
            var p = new Vector2(t.position.x, t.position.z);
            spots.Add(new Spot { name = name, a = p, b = p, reach = reach });
        }

        void Box(string name, Bounds b, float reach) =>
            spots.Add(new Spot { name = name, a = new Vector2(b.center.x, b.center.z), b = new Vector2(b.center.x, b.center.z), half = new Vector2(b.extents.x, b.extents.z), reach = reach });

        static float Away(in Spot s, Vector2 p)
        {
            Vector2 on = s.a, along = s.b - s.a;
            if (along.sqrMagnitude > 0.01f) on += along * Mathf.Clamp01(Vector2.Dot(p - s.a, along) / along.sqrMagnitude);
            Vector2 d = p - on;
            return new Vector2(Mathf.Max(0f, Mathf.Abs(d.x) - s.half.x), Mathf.Max(0f, Mathf.Abs(d.y) - s.half.y)).magnitude;
        }

        /// <summary>The name of the place at a point of the scene.</summary>
        public string At(Vector3 where)
        {
            var p = new Vector2(where.x, where.z);
            foreach (var s in mainStreet) if (Away(s, p) < s.reach) return town;
            string name = town;
            float best = float.MaxValue;
            foreach (var s in spots)
            {
                float d = Away(s, p);
                if (d < best && d < s.reach) { best = d; name = s.name; }
            }
            return name;
        }

        /// <summary>Every name that can be given here, once each (for the checks).</summary>
        public List<string> Names()
        {
            var all = new List<string> { town };
            foreach (var s in spots) if (!all.Contains(s.name)) all.Add(s.name);
            return all;
        }
    }
}
