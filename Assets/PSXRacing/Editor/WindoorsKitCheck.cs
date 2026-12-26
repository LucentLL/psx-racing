using System.IO;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// Which of the owner's Windoors pictures are staged in this project (tools/windoors-kit.ps1; never in the repository), for
    /// the build's log. The hill was made from a real system's wallpaper photo: a player for the public stops on it.
    /// </summary>
    public static class WindoorsKitCheck
    {
        const string Root = "Assets/PSXRacing/Resources/Devices/WindoorsKit/";
        static bool Teal => File.Exists(Root + "teal.png");
        static bool Hill => File.Exists(Root + "hill.png");

        public static string Line => "WINDOORS: " + (Hill ? "HILL WALLPAPER IN THIS BUILD, NOT FOR SALE" : Teal ? "the teal picture" : "no picture staged, the desk has its own pattern and door");

        /// <summary>Why a player for the public cannot be made of this project, or null.</summary>
        public static string PublicRefusal => Hill
            ? "the hill wallpaper is staged in " + Root + ": tools\\windoors-kit.ps1 -Dest <project> without -WithHill takes it out" : null;
    }
}
