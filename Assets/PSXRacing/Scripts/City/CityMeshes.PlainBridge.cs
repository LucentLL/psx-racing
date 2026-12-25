using System.Collections.Generic;

namespace PSXRacing.City
{
    public static partial class CityMeshes
    {
        // =====================================================================
        //  A SMALL BRIDGE AS THE PHOTO SHOWS IT (CROSSING144, 12-25). Every bridge of the city gets a deck of bare concrete, 20 m of
        //  wall on the ground past both its ends and a steel lead-in after that: right for a freeway, wrong for a two-lane road over
        //  a creek. Shopton Road's bridge (put back 12-25, tools/city/reopened_ways.json) has the road's own asphalt across it and
        //  rails that stop where the bridge stops. For the streets listed here the wall goes only as far past the deck as the bridge
        //  in the photo does, slopes down over the last 1.5 m, and the deck wears the road's surface. How wide the road and the
        //  bridge are is not decided here: tools/city/reopened_sides.json, in the lane plan.
        //  PSX_CITY_PLAINBRIDGE=0: a bridge like every other.
        // =====================================================================
        public static bool PlainBridgeOn = System.Environment.GetEnvironmentVariable("PSX_CITY_PLAINBRIDGE") != "0";
        /// <summary>Street: metres of wall past the deck's end on it. Read from the State's overhead photo: the rails run from 2 m before to 26 m past
        /// the west end of a deck that is 18.7 m long on the map; the slope at each end is the last piece of that, not added to it.</summary>
        static readonly (int edge, float past, string name)[] PlainBridgeList = { (19648, 0.5f, "Shopton Road"), (25564, 0.5f, "Shopton Road"), (13141, 5.8f, "Shopton Road") };
        /// <summary>The wall slopes down to a curb over this on the ground past it.</summary>
        const float PlainSlopeM = 1.5f;
        static readonly Dictionary<int, float> plainBridge = new Dictionary<int, float>();
        /// <summary>The reach of the approach wall on the street StructureEnds was asked for last.</summary>
        static float approachNow = ApproachRailM, sampleReach = ApproachRailM; static bool plainNow, samplePlain;

        static void PlainBridges(CityMap map)
        {
            plainBridge.Clear(); if (!PlainBridgeOn || map.listHash != 0xb2aa3453u) return;
            foreach (var (edge, past, name) in PlainBridgeList) if (edge >= map.edges.Length || map.edges[edge].name != name) return;
            foreach (var (edge, past, _) in PlainBridgeList) plainBridge[edge] = past;
        }
    }
}
