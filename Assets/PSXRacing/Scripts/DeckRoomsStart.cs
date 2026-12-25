using UnityEngine;

namespace PSXRacing
{
    /// <summary>THE DECKS' ROOMS START OFF (12-24): the insides behind a parking deck's openings (City.CityDeckLook.Rooms) wait for their
    /// price to be measured. Before LabSwitches.Boot (BeforeSceneLoad), which reads the live value and then puts the saved LAB choice in:
    /// a choice of DECK INTERIORS still wins. PSX_DECKROOMS=1 = on. Outside Scripts/City, so the baked tiles stay valid.</summary>
    public static class DeckRoomsStart
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void Off() => City.CityDeckLook.Rooms = System.Environment.GetEnvironmentVariable("PSX_DECKROOMS") == "1";
    }
}
