using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// (ground-1224) What the floor of a city wood wears (WoodFloor.cs): the forest packs' leaf litter the mountain stages have already, one a
    /// dress, named in Resources/WoodFloorSet.asset. The asset is not in the repo (it points at store files); it is made before every
    /// Windows player build and by the tools, costs a second, and is taken away where the packs are not staged: the floor then wears the
    /// median beds' mulch.
    /// </summary>
    public static partial class PSXRacingBuilder
    {
        const string WoodFloorPath = Root + "/Resources/" + WoodFloorSet.ResourcePath + ".asset";
        /// <summary>A repeat of the litter on the ground (m): the stages' (NMGroundScale: "the pack's floors read right at about 4 m").</summary>
        const float WoodFloorRepeatM = 4f;

        internal static WoodFloorSet EnsureWoodFloor(bool pc = true)
        {
            Texture2D T(string p) => AssetDatabase.LoadAssetAtPath<Texture2D>(p);
            // the Meadow's oak leaves lie in fall and winter; in spring and summer last year's, broken down, with shoots between them (the beech wood's)
            var oak = T(MeadowGroundDir + "/T_forest_ground_leaves_01_A_SM.tga"); var old = T(NMGroundDir + "/T_ground_beech_forest_leaves_02_BC_SM.tga"); if (old == null) old = T(NMGroundDir + "/T_ground_beech_forest_leaves_01_BC_SM.tga");
            if (oak == null) oak = old; if (old == null) old = oak;
            var s = AssetDatabase.LoadAssetAtPath<WoodFloorSet>(WoodFloorPath);
            if (!pc || old == null)
            {
                if (s != null) AssetDatabase.DeleteAsset(WoodFloorPath);
                Debug.Log("[WoodFloor] " + (pc ? "no forest pack staged: the woods' floor wears the mulch" : "not a Windows build: none"));
                return null;
            }
            bool fresh = s == null;
            if (fresh)
            {
                if (!AssetDatabase.IsValidFolder(Root + "/Resources")) AssetDatabase.CreateFolder(Root, "Resources");
                s = ScriptableObject.CreateInstance<WoodFloorSet>();
            }
            s.tex = new[] { oak, old, old, oak };
            // (nearly neutral: the packs' leaves are brown already, a warm tint made them orange under the film grade)
            s.tint = new[] { new Color(0.96f, 1.00f, 1.06f), new Color(1.24f, 1.22f, 1.14f), new Color(1.22f, 1.18f, 1.12f), new Color(1.03f, 1.01f, 0.97f) };
            s.repeatM = WoodFloorRepeatM;
            if (fresh) AssetDatabase.CreateAsset(s, WoodFloorPath);
            EditorUtility.SetDirty(s); AssetDatabase.SaveAssetIfDirty(s);
            Debug.Log($"[WoodFloor] {old.name} ({old.width}) and {oak.name} ({oak.width}), {s.repeatM} m a repeat");
            return s;
        }
    }

    /// <summary>The set is there in every Windows player, whichever way it is built.</summary>
    sealed class WoodFloorBuildStep : IPreprocessBuildWithReport
    {
        public int callbackOrder => -50;
        public void OnPreprocessBuild(BuildReport report) => PSXRacingBuilder.EnsureWoodFloor(report.summary.platform == BuildTarget.StandaloneWindows64);
    }
}
