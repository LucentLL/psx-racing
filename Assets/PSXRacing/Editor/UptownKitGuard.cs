using System.IO;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

namespace PSXRacing.EditorTools
{
    /// <summary>The Uptown wall arrays (tools/uptown-kit.ps1) lie under Resources, and Resources ship whole. The look that drew them is
    /// gone since 12-31 (LabSwitches.cs): no build carries its 188 MB. A build for any platform stops while they are in the project.</summary>
    public class UptownKitGuard : IPreprocessBuildWithReport
    {
        public int callbackOrder => -100;
        public void OnPreprocessBuild(BuildReport report)
        {
            if (Directory.Exists("Assets/PSXRacing/Resources/UptownR2") && Directory.GetFiles("Assets/PSXRacing/Resources/UptownR2", "*.asset").Length > 0)
                throw new BuildFailedException("The Uptown wall arrays (188 MB) no longer ship: run tools\\uptown-kit.ps1 -Remove -Dest <this project>, then build again.");
        }
    }
}
