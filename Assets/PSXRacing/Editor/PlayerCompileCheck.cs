using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Player;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE GAME'S CODE AS A PLAYER GETS IT, without building one (12-29, before the first build with PSXRacing.Fast): every runtime assembly compiled
    /// for Windows and for Android without the editor's defines, in about a minute. -executeMethod PSXRacing.EditorTools.PlayerCompileCheck.Run,
    /// PSX_CB_OUT the folder: the assemblies stay there, for a look at them.
    /// </summary>
    public static class PlayerCompileCheck
    {
        public static void Run()
        {
            string root = Path.GetFullPath(System.Environment.GetEnvironmentVariable("PSX_CB_OUT") ?? "Temp/PlayerCompile"); var log = new System.Text.StringBuilder(); bool ok = true;
            foreach (var (target, group) in new[] { (BuildTarget.StandaloneWindows64, BuildTargetGroup.Standalone), (BuildTarget.Android, BuildTargetGroup.Android) })
            {
                string dir = Path.Combine(root, target.ToString()); if (Directory.Exists(dir)) Directory.Delete(dir, true); Directory.CreateDirectory(dir);
                string word;
                try
                {
                    var r = PlayerBuildInterface.CompilePlayerScripts(new ScriptCompilationSettings { target = target, group = group, options = ScriptCompilationOptions.None }, dir);
                    var got = r.assemblies != null ? r.assemblies.Select(Path.GetFileName).ToArray() : new string[0]; bool fast = got.Contains("PSXRacing.Fast.dll"), game = got.Contains("Assembly-CSharp.dll");
                    ok &= fast && game; word = $"{(fast && game ? "ok  " : "FAIL")} {target}: {got.Length} assemblies, PSXRacing.Fast {fast}, Assembly-CSharp {game}, no editor assembly among them {!got.Any(n => n.Contains("Editor"))}";
                }
                catch (System.Exception e) { ok = false; word = $"FAIL {target}: {e.Message}"; }
                log.AppendLine(word); Debug.Log("[PlayerCompileCheck] " + word);
            }
            log.AppendLine(ok ? "PLAYER COMPILE OK" : "PLAYER COMPILE FAILED");
            Directory.CreateDirectory(root); File.WriteAllText(Path.Combine(root, "PSXRacing_playercompile.txt"), log.ToString());
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
        }
    }
}
