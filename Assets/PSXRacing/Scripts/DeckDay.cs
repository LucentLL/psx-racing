using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// DAYLIGHT IN THE PARKING DECKS (light154, 2026-12-31). By day a deck was nearly black behind its openings. DrDay in Shaders/PSXDeckRoom.cginc lets the
    /// light in through the open sides, the sunlit street's light with it, dimmer toward the middle, and the tubes burn by day. This is its one number: 1 the
    /// daylight, 0 as it was (LAB "PARKING DECKS: DAYLIGHT", live; PSX_DECKDAY=0). Outside Scripts/City, so the baked tiles stay valid.
    /// </summary>
    public static class DeckDay
    {
        public const string Env = "PSX_DECKDAY";
        static bool on = true;
        public static bool On { get => on; set { on = value; Push(); } }
        static readonly int Id = Shader.PropertyToID("_PSXDeckDay");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Start() => On = System.Environment.GetEnvironmentVariable(Env) != "0";

        public static void Push() => Shader.SetGlobalFloat(Id, on ? 1f : 0f);
    }
}
