using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// PC142: CHARLOTTE LOADS IN A PLAYER (REVIEW, 12-25). Two rules of 12-24 for the yellow lines (LineModel.PatchLinesOn and
    /// LineModel.YellowCurveOn) ask how far a road runs to a surveyed junction patch, and CityMeshes.YcRoom reads that from the bake's
    /// patch plan. A player has no such plan: null, an exception in the middle of the lane paint, and no city. The lines themselves are
    /// in the tiles, baked with both rules on; what a player works out for himself (signals, stop lines, traffic, race lines) does not
    /// need them. So they are off wherever the city is seen as a player sees it: in the player from the start, and in the editor
    /// while the road heights are made for him (Editor/CityHeightsBake.cs). It stands outside Scripts/City, so the tiles stay good.
    /// PC143 asks for the plan in YcRoom itself, and this file goes.
    /// </summary>
    public static class CityPlayerLines
    {
        /// <summary>Both rules off, before the map is read. Gives back what they were (<see cref="Back"/>).</summary>
        public static (bool patch, bool curve) Off()
        {
            var was = (City.LineModel.PatchLinesOn, City.LineModel.YellowCurveOn);
            City.LineModel.PatchLinesOn = City.LineModel.YellowCurveOn = false;
            return was;
        }
        public static void Back((bool patch, bool curve) was) { City.LineModel.PatchLinesOn = was.patch; City.LineModel.YellowCurveOn = was.curve; }

#if !UNITY_EDITOR
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void InThePlayer() => Off();
#endif
    }
}
