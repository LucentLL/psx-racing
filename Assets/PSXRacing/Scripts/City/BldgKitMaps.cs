using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>The building pieces' normal and roughness maps (CityPropKit.Bldg.cs, Editor/BldgKitImport.cs): held apart from
    /// the materials so only a PC (the HD tier) loads them.</summary>
    public class BldgKitMaps : ScriptableObject
    {
        public Material[] mats;
        public Texture2D[] nrm, rough;
    }
}
