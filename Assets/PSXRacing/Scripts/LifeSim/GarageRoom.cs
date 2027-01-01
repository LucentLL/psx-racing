using System;
using UnityEngine;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// THE GARAGE ON ONE SCREEN (garage153; owner, 2026-12-31: "Similar to the computer desk, I want garage and parts to be all on
    /// screen"). LAB "garageroom", ON; PSX_GARAGEROOM=0 / 1. OFF, or in a build whose rooms are older than this: MY CARS with its row of
    /// buttons and the INVENTORY tab, as before.
    ///
    /// The things are pieces of the room's own model (Editor/EnvRoomPlans.Garage.cs, "Thing_name" in EnvRooms/Home). The camera and the
    /// lit thing: CarViewer.Garage.cs. The page: LifeHomeScreen.GarageRoom.cs.
    /// </summary>
    public static class GarageRoom
    {
        public static bool On = Environment.GetEnvironmentVariable("PSX_GARAGEROOM") != "0";

        static int inBuild = -1;
        /// <summary>Does this build's garage have the things? (A line of text beside the room, so nobody loads the room to ask.)</summary>
        public static bool InBuild
        {
            get { if (inBuild < 0) inBuild = Resources.Load<TextAsset>("EnvRooms/Home_things") != null ? 1 : 0; return inBuild == 1; }
        }
        /// <summary>(tools) the rooms of the project have changed.</summary>
        public static void Forget() => inBuild = -1;

        public static bool Ready => On && HomeMenu.On && Showroom.On && EnvRoom.On && InBuild;

        /// <summary>What can be picked, and the page each opens. The car opens its own page.</summary>
        public static readonly (string id, string page)[] Things =
        {
            ("box", "toolbox"), ("rack", "wheels"), ("parts", "parts"), ("jack", "garagejack"), ("stands", "garagejack"), ("gas", "garagegas"), ("lift", "garagejack"), ("impact", "toolbox"), ("lamp", "toolbox"),
        };

        public static string PageOf(string id) { foreach (var t in Things) if (t.id == id) return t.page; return null; }
        /// <summary>The thing the camera goes to for a page: the first of them that stands there.</summary>
        public static string ThingOf(string page, LifeState s) { foreach (var t in Things) if (t.page == page && (Needs(t.id) == null || Toolbox.Owned(s, Needs(t.id)))) return t.id; return ""; }

        /// <summary>The tool that must be owned for the thing to stand there; null = it always does. (The jack and the stands are one tool,
        /// bought like the rest: Toolbox.All. Sold apart one day, the stands need their own id here.)</summary>
        public static string Needs(string id) =>
            id == "impact" ? Toolbox.Impact : id == "lamp" ? Toolbox.Lamp : id == "scope" ? Toolbox.Scope : id == "lift" ? Toolbox.Lift : id == "jack" || id == "stands" ? Toolbox.Jack : null;
    }
}
