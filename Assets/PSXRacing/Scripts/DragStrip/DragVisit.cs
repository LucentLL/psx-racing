using System.Globalization;
using PSXRacing.City;
using PSXRacing.LifeSim;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// A NIGHT AT THE STRIP, CHOSEN FROM A MENU (dragvisit-1226; the owner, 2026-12-26: "I didn't see the drag strip in game to
    /// race on from the race track menu. You can also add it to the Charlotte Map since that area is already in the game").
    ///
    /// The strip is a course of its own in the track lists (<see cref="TrackCatalog.Strip"/>, an index beside the catalog's so no saved
    /// index moves) and a place on the city map. Either way it is the free-roam city that loads: a visit sets him down in the
    /// waiting line with a pair or two ahead of him, or in a lane at the tree; a drive from the map starts at home with the
    /// strip as the round map's destination. Test and tune: no purse, nothing at stake, his best time is kept.
    /// Everything here is there only while the rows DRAG STRIP IN CONCORD and its tree are on.
    /// </summary>
    public static class DragVisit
    {
        public const string PlaceId = "dragstrip";
        /// <summary>Where a visit begins (<see cref="RaceHandoff.DragSeat"/>).</summary>
        public const int InLine = 1, AtTree = 2;

        static readonly CultureInfo CI = CultureInfo.InvariantCulture;

        /// <summary>Is there a strip to offer in this build, with the rows as they are chosen?</summary>
        public static bool InMenu => DragStrip.Chosen && DragRun.Chosen && Edition.HasCharlotte &&
            TrackCatalog.TryIndexOfShipped("Charlotte", out int roam) && TrackCatalog.SceneShipped(TrackCatalog.SceneIndex(roam));

        // ---- where it is, for menus that never read the strip's own file (DragSite.Read has the same frame) ----
        const double X0 = 11935.671684, Z0 = 19614.472448; const float DX = 0.87373827f, DZ = 0.48639638f;
        /// <summary>A place of the strip (s down the track, t to its right) on the city's plan, m.</summary>
        public static Vector2 Plan(float s, float t) => new Vector2((float)(X0 + DX * (double)s + DZ * (double)t), (float)(Z0 + DZ * (double)s - DX * (double)t));
        /// <summary>The mouth of the drive in, on the boulevard: where a route to the strip ends.</summary>
        public static Vector2 Gate => Plan(-586f, -152f);
        /// <summary>The strip on the city square, 0 to 1 from its south-west corner (Place.at): where it is (0.748, 0.766), a hair to the west so
        /// that its mark touches no other where a wide window cuts the map's north off.</summary>
        public static readonly Vector2 OnMap = new Vector2(0.737f, 0.766f);

        /// <summary>The menus' copy of the course: the line, the finish and the straight between them.</summary>
        internal static void RouteFacts(TrackCatalog.TrackDef def)
        {
            def.routeLengthM = DragSite.QuarterMile; def.routeStartM = 0f; def.routeFinishM = DragSite.QuarterMile;
            def.stageAttribution = "Map (c) OpenStreetMap contributors.";
            int n = Mathf.RoundToInt(DragSite.QuarterMile / TrackCatalog.Spacing) + 1; def.routePts = new Vector3[n];
            for (int i = 0; i < n; i++) { var p = Plan(i * TrackCatalog.Spacing, 0f); def.routePts[i] = new Vector3(p.x, 0f, p.y); }
        }

        // ---- going there --------------------------------------------------------------------------------------------------
        /// <summary>The request, over one the caller has filled for the open city (car, hour, weather, fuel).</summary>
        public static void Ask(int seat, bool routeOnly)
        {
            RaceHandoff.DragSeat = routeOnly ? 0 : seat; RaceHandoff.DragRoute = routeOnly; RaceHandoff.DragBest = ""; done = false;
        }
        static bool done;
        /// <summary>The city is loaded for the visit, the first time or once more: the seat is there to be taken.</summary>
        internal static void Again() { done = false; }
        /// <summary>He is here because he chose the strip in a menu: LEAVE ends the drive.</summary>
        public static bool Visiting => RaceHandoff.DragSeat != 0 && CityMode.Instance != null;
        /// <summary>He was set down there, the weather shut the strip and he has not run: the way home takes no block of the day (RaceHandoff.DragFree).</summary>
        public static bool Free => Visiting && DragRun.Active != null && DragRun.Active.WashedOut;
        /// <summary>He is on his way home from a strip that the weather has shut (RaceHandoff.DragRained).</summary>
        public static bool Rained => DragRun.Active != null && DragRun.Active.shut != DragWeather.Shut.No;
        /// <summary>The seat still to be taken, once the strip stands; asked once a load.</summary>
        internal static int TakeSeat() { if (RaceHandoff.DragSeat == 0 || done) return 0; done = true; return RaceHandoff.DragSeat; }

        /// <summary>The round map's destination on the way there, until he is on the grounds. False: the HUD's own.</summary>
        public static bool Cue(CarController car, out string label, out Vector2 at)
        {
            label = DragRun.Place; at = Gate; if (!RaceHandoff.DragRoute || car == null || !DragStrip.Open) return false;
            if (DragStrip.NameAt(car) != null) { RaceHandoff.DragRoute = false; return false; }
            return true;
        }

        // ---- his best -----------------------------------------------------------------------------------------------------
        /// <summary>A run of his that went through the traps in his own lane.</summary>
        internal static void Offer(double et, double mph, string car)
        {
            if (!(et > 0.0) || !RaceHandoff.FromLifeSim) return;
            if (!(RaceHandoff.DragBestEt > 0f) || et < RaceHandoff.DragBestEt) { RaceHandoff.DragBestEt = (float)et; RaceHandoff.DragBest = Words((float)et, (float)mph); }
            if (ArcadeMode.Active) { ArcadeMode.OfferBest(TrackCatalog.StripId, (float)et, car); return; }
            var s = Edition.HasCareer ? LifeSimManager.State : null; int ms = Mathf.RoundToInt((float)(et * 1000.0));
            if (s == null || s.dragBestMs > 0 && ms >= s.dragBestMs) return;
            s.dragBestMs = ms; s.dragBestMph10 = Mathf.RoundToInt((float)(mph * 10.0)); s.dragBestCar = car ?? ""; s.dragBestDay = s.day;
        }
        static string Words(float et, float mph) => et.ToString("0.000", CI) + " AT " + (SpeedUnits.Mph ? mph.ToString("0.0", CI) + " MPH" : (mph * 1.609344f).ToString("0.0", CI) + " KM/H");
        /// <summary>His record in this career, "14.862 AT 93.3 MPH", or null.</summary>
        public static string Best(LifeState s) => s == null || s.dragBestMs <= 0 ? null : Words(s.dragBestMs / 1000f, s.dragBestMph10 / 10f);
        /// <summary>What the diary says of the drive that just ended, or null when it was no visit.</summary>
        public static string Diary() => RaceHandoff.DragSeat == 0 ? null : RaceHandoff.DragFree ? "at " + Title(DragRun.Place) + ", closed by the weather: no runs" : "test and tune at " + Title(DragRun.Place) + " — " + (string.IsNullOrEmpty(RaceHandoff.DragBest) ? "no time" : "best " + RaceHandoff.DragBest.ToLowerInvariant());
        static string Title(string s) => CI.TextInfo.ToTitleCase(s.ToLowerInvariant());
    }
}
