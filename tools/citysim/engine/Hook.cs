// CITYSIM: where an editor job asks for a tile (CityMeshes.Build), the relinker sends the call through here. With Serve set, the tile
// comes from there (a worker process); without it the job builds the tile itself, as in Unity.
using System;

namespace CitySim
{
    public static class Hook
    {
        /// <summary>map, trims, buildings, tx, tz -> the tile, or null.</summary>
        public static Func<object, object, object, int, int, object> Serve;
        public static bool On => Serve != null;
        public static object Tile(object map, object trims, object buildings, int tx, int tz) => Serve(map, trims, buildings, tx, tz);
    }
}
