using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>THE FLICKER CHECK's view of the lamp table (round FLICKER-1214, Editor/FlickerCheck.Lights.cs):
    /// the lamps the driver's eye chose at the last ranking, read only. Nothing in the game calls it.</summary>
    public static partial class StreetLights
    {
        /// <summary>The chosen table: each lamp's handle, rank weight (before its own distance fade), position
        /// and whether it is a street lamp (false: a car's tail lamp point).</summary>
        public static int ProbeChosen(List<(int handle, float rank, Vector3 pos, bool street)> into)
        {
            into.Clear();
            for (int h = 0; h < chosenCount; h++)
            {
                if (!Valid(chosenHandle[h], out int slot)) continue;
                into.Add((chosenHandle[h], chosenRank[h], entries[slot].pos, entries[slot].kind == Kind.Street));
            }
            return into.Count;
        }
    }
}
