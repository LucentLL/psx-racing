using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>The main object of a lab build's mesh bundle (PSXRacingBuilder.LabBundleAdd, PSX_LAB_BUNDLE=1): the project
    /// writes assets as text, and a stage's meshes are 3 GB of it; this one's file is written binary.</summary>
    [PreferBinarySerialization]
    public class LabMeshBundle : ScriptableObject { public string venue; public int part; }
}
