using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// (STAGE-1219, the owner's slide 3: "Unidentified artifact. May be similar to title screen mountains", a huge flat black
    /// triangle at Bat Cave) THE FAR CROWN SHELLS' FOLD. PSX/Lit folds a shell vertex away where the shells do not stand
    /// (nearer than the rise, 1.4 km, or past their reach). It used to put the vertex on its chunk's origin; a triangle
    /// across that line, one vertex folded and two standing, was then drawn from the origin - under the land at the
    /// chunk's corner - up to the crowns: a flat dark sheet across the road or the mountains. NEW folds a vertex where it
    /// stands, sunk under its own land (the shell's lift at nothing), so a triangle across the line stays under the land.
    /// Global _PSXShellFoldOld (1 = OLD). LAB row "shellfold"; PSX_SHELLFOLD=0 = OLD. Costs nothing measurable: the same
    /// vertices; the shells within 1.4 km are now rasterised under the land and rejected by depth.
    /// </summary>
    public static class FarShellFold
    {
        static readonly int Id = Shader.PropertyToID("_PSXShellFoldOld");
        static bool on = System.Environment.GetEnvironmentVariable("PSX_SHELLFOLD") != "0";
        public static bool Default => true;
        public static bool On { get => on; set { on = value; Push(); } }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
#endif
        public static void Push() => Shader.SetGlobalFloat(Id, on ? 0f : 1f);
    }
}
