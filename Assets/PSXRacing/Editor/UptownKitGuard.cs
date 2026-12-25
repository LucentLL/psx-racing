using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

namespace PSXRacing.EditorTools
{
    /// <summary>The Uptown wall arrays (tools/uptown-kit.ps1) lie under Resources, and Resources ship whole: 180 MB a phone or a
    /// browser never draws. A build for anything but the PC stops while they are in the project.</summary>
    public class UptownKitGuard : IPreprocessBuildWithReport
    {
        public int callbackOrder => -100;
        public void OnPreprocessBuild(BuildReport report)
        {
            var t = report.summary.platform;
            if (t == BuildTarget.StandaloneWindows64 || t == BuildTarget.StandaloneWindows) return;
            if (File.Exists("Assets/PSXRacing/Resources/UptownR2/Colour.asset"))
                throw new BuildFailedException("The Uptown wall arrays are PC only: run tools\\uptown-kit.ps1 -Remove -Dest <this project>, then build again.");
        }
    }
}
