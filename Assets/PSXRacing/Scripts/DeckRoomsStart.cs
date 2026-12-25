using UnityEngine;

namespace PSXRacing
{
    /// <summary>HOW THE DECKS' ROOMS START (12-24): the insides behind a parking deck's openings (City.CityDeckLook.Rooms) are ON; PSX_DECKROOMS=0
    /// = the dark band. (They were off until their price was measured: DeckGpu in CityRefSpots.Decks1224.cs.) Before LabSwitches.Boot
    /// (BeforeSceneLoad), which reads the live value and then puts the saved LAB choice in. Outside Scripts/City, so the baked tiles stay valid.</summary>
    public static class DeckRoomsStart
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void Set() => City.CityDeckLook.Rooms = System.Environment.GetEnvironmentVariable("PSX_DECKROOMS") != "0";
    }
}
