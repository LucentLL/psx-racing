using UnityEngine;

namespace PSXRacing.LifeSim
{
    /// <summary>What the place does for the seller's pages when they come up where the car stands (Town/CityVisit.cs).</summary>
    public interface ISpotHost
    {
        /// <summary>The pages lead away from the car, to this one of the house's: "garage" when it was bought, "market" when he
        /// stepped back or walked away (then LifeState.activeViewing is empty).</summary>
        void Close(string to);
        /// <summary>He has the keys: out with it, here.</summary>
        void TestDrive(Viewing v);
        /// <summary>A line for the street, when the page it belongs to is gone.</summary>
        void Say(string line);
    }

    /// <summary>
    /// THE SELLER'S PAGES AT THE SELLER'S (LAB "cityvisit", 2026-12-26). Looking at a car for sale and getting under it are pages
    /// of the house menu. For a car that stands in Charlotte they come up over the street he stands in, with no scene loaded: this
    /// is that menu with those pages only. Any other page they lead to is the way out.
    /// </summary>
    public partial class LifeHomeScreen
    {
        /// <summary>The place the pages are up at; null: this is the house's menu.</summary>
        ISpotHost spot;
        bool spotLeft;

        /// <summary>The seller's page (<paramref name="page"/> "viewing"), or the look under the car ("inspect").</summary>
        public static LifeHomeScreen AtSpot(ISpotHost host, Transform parent, int order, string page, string carId, string say)
        {
            var go = new GameObject("SellerPage");
            go.transform.SetParent(parent, false);
            var m = go.AddComponent<LifeHomeScreen>();
            m.spot = host;
            m.tab = page;
            m.inspectCarId = carId;
            InspectReturnScene = -1;   // (finishing the inspection is a page here, not a scene)
            MenuKit.EnsureEventSystem();
            m.canvas = MenuKit.Canvas(go.transform, "HomeCanvas", order);
            m.screenWatch = new MenuKit.ScreenWatch();
            MenuKit.Panel(m.canvas.transform, "Backdrop", MenuKit.Bg);
            MenuKit.GridBackdrop(m.canvas.transform);
            MenuKit.Scanlines(m.canvas.transform);
            m.BuildChrome();
            m.Rebuild();
            if (!string.IsNullOrEmpty(say)) m.Toast(say);
            return m;
        }

        static bool SpotHas(string page) => page == "viewing" || page == "inspect" || page == "inspectfocus" || page == "wheels" || page == "profile";

        /// <summary>Rebuild at the seller's: one of his pages, or out.</summary>
        void SpotRebuild()
        {
            if (spotLeft) return;
            if (tab == "viewing" && Viewings.ByKey(S, S.activeViewing) == null) tab = "market";
            if (!SpotHas(tab)) { spotLeft = true; spot.Close(tab); return; }
            // The house's pages set the next drive's weather back to the calendar's. There is no next drive: he stands in this one.
            int day = RaceHandoff.CalendarDay, weather = RaceHandoff.WeatherOverride, sky = RaceHandoff.SkyOverride, road = RaceHandoff.RoadOverride, climate = RaceHandoff.ClimateDay;
            float rain = RaceHandoff.RainRateOverride;
            var picks = RaceHandoff.Picks;
            try { RebuildPage(); }
            finally
            {
                RaceHandoff.CalendarDay = day; RaceHandoff.WeatherOverride = weather; RaceHandoff.SkyOverride = sky; RaceHandoff.RoadOverride = road;
                RaceHandoff.ClimateDay = climate; RaceHandoff.RainRateOverride = rain; RaceHandoff.Picks = picks;
            }
        }

        /// <summary>The house menu's own keys, as far as these pages have a use for them: the car turns, a page's screens turn, B goes back.</summary>
        void SpotTick()
        {
            if (spotLeft) return;
            TickToast();
            TickScreenWatch();
            if (spotLeft || PauseMenu.IsOpen && !(spot is ProfileOver)) return;   // (his own page stands over the pause menu)
            var pad = UnityEngine.InputSystem.Gamepad.current;
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (viewer != null && viewer.Visible)
            {
                float turn = CarViewer.TurnInput();
                if (turn != 0f) viewer.Nudge(-turn * 200f * Time.unscaledDeltaTime);
            }
            int step = pad != null && pad.rightShoulder.wasPressedThisFrame || kb != null && kb.pageDownKey.wasPressedThisFrame ? 1
                     : pad != null && pad.leftShoulder.wasPressedThisFrame || kb != null && kb.pageUpKey.wasPressedThisFrame ? -1 : 0;
            if (PagerInput(step)) return;
            if (pad != null && pad.buttonEast.wasPressedThisFrame || kb != null && kb.escapeKey.wasPressedThisFrame) GoBack();
        }

        /// <summary>GO AND SEE IT, in Charlotte. False: it is the seller's lot of its own, as before (no Charlotte in this build, no
        /// car he can drive there in).</summary>
        bool SeeItInCharlotte(CarListing listing)
        {
            if (!Town.CityVisit.On || listing == null || !S.newspaper.Contains(listing)) return false;
            if (LifeRules.DriveRefusal(S, S.ActiveCar) != null || S.ActiveCar == null || S.ActiveCar.fuel <= DriveFuelPct) return false;
            if (!TrackCatalog.TryIndexOfShipped("Charlotte", out int roam) || !TrackCatalog.SceneShipped(TrackCatalog.SceneIndex(roam))) return false;
            var spotFor = Town.CitySpots.Of(S, listing);
            if (spotFor == null) return false;
            var v = Viewings.Open(S, listing, "paper");
            S.activeViewing = v.key;
            buyTarget = null;
            Town.CityVisit.Begin(v);
            if (StartFreeRoam()) return true;
            Town.CityVisit.Over();
            return false;
        }

        /// <summary>For the paper's rows: the street, last, so that it is the fact that goes where a row is too narrow.</summary>
        string AdvertStreet(CarListing listing)
        {
            if (!Town.CityVisit.On) return "";
            var at = Town.CitySpots.Of(S, listing);
            return at == null ? "" : "  ·  " + at.street;
        }

        /// <summary>For an advert's page: where the car can be seen, and who sells it; null while that is nowhere (LAB "cityvisit" off).</summary>
        string AdvertAddress(CarListing listing, bool who)
        {
            if (!Town.CityVisit.On || !S.newspaper.Contains(listing)) return null;
            var at = Town.CitySpots.Of(S, listing);
            return at == null ? null : at.Address + (who ? "  ·  " + Town.CitySpots.Seller(listing) : "");
        }
    }
}
