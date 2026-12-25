using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// THE PARKING DECKS' LOOK (decks2-1224): the material of the slot DeckRoom and the one number that says how its openings are drawn -
    /// PSX/DeckRoom's traced room on a PC, a plain dark band on a phone. LAB "DECK INTERIORS" turns the rooms off and on in the drive.
    /// The kit's surface sheet (Art/CityDeck/deck_room.png, tools/deck-kit.ps1) is paid art and not in the repository: without it the
    /// material's own mid grey stands in.
    /// </summary>
    public static class CityDeckLook
    {
        /// <summary>The rooms behind the openings (PSX_DECKROOMS=1; OFF by default, the dark band, until their price is measured).</summary>
        public static bool Rooms = System.Environment.GetEnvironmentVariable("PSX_DECKROOMS") == "1";

        static readonly int RoomId = Shader.PropertyToID("_PSXDeckRoom");
        static Material made;

        /// <summary>At the city's start, and after the LAB row changed.</summary>
        public static void Push() => Shader.SetGlobalFloat(RoomId, Rooms && PlatformProfile.PC ? 1f : 0f);

        /// <summary>The material where the city kit is older than the slot.</summary>
        public static Material Fallback()
        {
            if (made != null) return made;
            var sh = Shader.Find("PSX/DeckRoom");
            return sh == null ? null : made = new Material(sh) { name = "CityDeckRoom (made)", hideFlags = HideFlags.HideAndDontSave };
        }
    }
}
