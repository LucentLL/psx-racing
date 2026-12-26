using UnityEditor;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// (knock-1226) A stage's signs keep a mesh of their own in the game: batched with the rest of the stage they could not be read there,
    /// and no sign could be taken out. One more draw a stage. In a build and in the editor's play mode; no scene is written.
    /// </summary>
    class KnockUnbatcher : UnityEditor.Build.IProcessSceneWithReport
    {
        public int callbackOrder => int.MinValue + 101;   // before the static batching
        public void OnProcessScene(UnityEngine.SceneManagement.Scene scene, UnityEditor.Build.Reporting.BuildReport report)
        {
            int n = 0;
            foreach (var root in scene.GetRootGameObjects())
                foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (r.name != "SideSigns" && !r.name.StartsWith("MechanicDrum")) continue;
                    var f = GameObjectUtility.GetStaticEditorFlags(r.gameObject);
                    if ((f & StaticEditorFlags.BatchingStatic) == 0) continue;
                    GameObjectUtility.SetStaticEditorFlags(r.gameObject, f & ~StaticEditorFlags.BatchingStatic);
                    n++;
                }
            if (n > 0) Debug.Log("[KnockUnbatcher] " + scene.name + ": " + n + " sign mesh(es) and drums keep their own mesh");
        }
    }
}
