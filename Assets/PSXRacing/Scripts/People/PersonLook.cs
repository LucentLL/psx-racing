using System;
using PSXRacing.LifeSim;

namespace PSXRacing.People
{
    /// <summary>
    /// WHO THE PLAYER IS, as the career keeps it (owner, 2026-12-30: "add to New Game character select [...] I eventually want to make a character
    /// creator based on these with body changing and modular clothing"). One key a part, not one number: today every key names the same ready figure of
    /// the owner's pack ("r100-014" = figure 14 of his 100), later each part is its own piece and a saved career needs no change. An ADDED field of
    /// LifeState: a career from before it reads an empty record, is asked once (LifeHomeScreen.Person.cs) and wears <see cref="Default"/> until then.
    /// </summary>
    [Serializable]
    public sealed class PersonLook
    {
        /// <summary>The LAB row "personpick": the page in NEW GAME, and the player's own figure kept out of the crowd.</summary>
        public static bool On { get => on; set { if (on == value) return; on = value; PeopleLife.Again(); } }
        static bool on = Environment.GetEnvironmentVariable("PSX_PERSONPICK") is string v ? v == "1" : PlatformProfile.PC;

        public const int Format = 1, Default = 8;
        const string Pack = "r100-";

        /// <summary>0 = never chosen (a career from before the page, or one begun with the row off).</summary>
        public int version;
        /// <summary>A career from before the page was shown it once and he said LATER: not asked again by itself, OPTIONS has it.</summary>
        public bool asked;
        public string body = "", head = "", hair = "", top = "", bottom = "", shoes = "";
        /// <summary>0 = as the body was made; the creator's sliders later.</summary>
        public float height, build;
        /// <summary>Empty = as painted.</summary>
        public string colors = "";
        /// <summary>THE PERSON HE MADE (save version 41, Wear.cs): the look as text; empty = the ready figure above, which stays in the record for a build without the wardrobe.</summary>
        public string wear = "";

        public static string KeyOf(int figure) => Pack + figure.ToString("000");

        /// <summary>A ready figure from head to foot.</summary>
        public static PersonLook Of(int figure)
        {
            string k = KeyOf(figure);
            return new PersonLook { version = Format, body = k, head = k, hair = k, top = k, bottom = k, shoes = k };
        }

        /// <summary>A person he made; <paramref name="ready"/>: the ready figure he had, for a build that has no wardrobe.</summary>
        public static PersonLook Of(Wear.Look look, int ready) { var p = Of(ready > 0 && ready <= 100 ? ready : Default); p.wear = look.Json; return p; }
        public bool Made => version > 0 && !string.IsNullOrEmpty(wear);
        /// <summary>The ready figure of the record, whatever else he wears.</summary>
        public int ReadyFigure { get { int n = version > 0 ? FigureOf(body) : 0; return n > 0 ? n : Default; } }

        public bool Chosen => version > 0 && (Made || FigureOf(body) > 0);

        /// <summary>The ready figure to draw today: the one chosen, else the default. A key of a later build that this one cannot read is the default too.</summary>
        public int Figure => Made && Wear.Ready ? Wear.Id : ReadyFigure;

        static int FigureOf(string key) =>
            key != null && key.Length == Pack.Length + 3 && key.StartsWith(Pack, StringComparison.Ordinal) && int.TryParse(key.Substring(Pack.Length), out int n) && n >= 1 && n <= 100 ? n : 0;

        /// <summary>The player's own figure, or 0 while the row is off or no career is loaded: nobody else at a place looks like him.</summary>
        public static int Mine { get { if (!On) return 0; var s = LifeSimManager.State; return s == null ? 0 : s.person != null ? s.person.Figure : Default; } }
    }
}
