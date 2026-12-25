using UnityEngine;

namespace PSXRacing
{
    /// <summary>What <see cref="WoodFloor"/> wears, a dress each (0 winter, 1 spring, 2 summer, 3 fall): the forest packs' leaf litter. Made by the
    /// editor (PSXRacingBuilder.EnsureWoodFloor) where the packs are staged; not in the repo, not in a phone or web build.</summary>
    public class WoodFloorSet : ScriptableObject
    {
        public const string ResourcePath = "WoodFloorSet";
        public Texture2D[] tex;
        public Color[] tint;
        public float repeatM = 4f;
    }
}
