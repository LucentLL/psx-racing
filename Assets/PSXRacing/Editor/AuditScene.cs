using System;
using System.IO;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// (auditscene-1223) THE SCENE AN AUDIT REPORTS ON. An audit that is given a scene file opens that file, and stops with an error
    /// when it is not there or when the scene in memory afterwards is another one. Until 2026-12-23 the obstacle audit took a path,
    /// did not look at it and opened Scenes/(venue).unity: a stage saved under another name was reported with an old scene's numbers.
    /// </summary>
    public static class AuditScene
    {
        /// <summary>The error of this check. Not to be caught and written down as one finding among others: there is no audit.</summary>
        public sealed class WrongScene : InvalidOperationException { public WrongScene(string m) : base("AUDIT SCENE: " + m) { } }

        static string Clean(string path) => (path ?? "").Replace('\\', '/');

        /// <summary>Opens the scene file and makes sure it is the one, and the only one, in memory.</summary>
        public static Scene Open(string id, string path)
        {
            path = Clean(path);
            if (path.Length == 0) throw new WrongScene("no scene file was named for " + id);
            if (!File.Exists(path)) throw new WrongScene(id + ": there is no " + path);
            EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            return Check(id, path);
        }

        /// <summary>The scene in memory is the file the report will name, whole and alone; else it throws.</summary>
        public static Scene Check(string id, string path)
        {
            path = Clean(path);
            var s = SceneManager.GetActiveScene();
            if (!s.IsValid() || !s.isLoaded) throw new WrongScene(id + ": no scene is loaded, " + path + " was asked for");
            if (!string.Equals(Clean(s.path), path, StringComparison.OrdinalIgnoreCase))
                throw new WrongScene(id + ": " + (string.IsNullOrEmpty(s.path) ? "an unsaved scene" : s.path) + " is in memory, " + path + " was asked for");
            if (SceneManager.sceneCount != 1) throw new WrongScene(id + ": " + SceneManager.sceneCount + " scenes are in memory beside " + path);
            return s;
        }

        /// <summary>For a report's head: which file, and when it was written.</summary>
        public static string Line(string path) => "  scene file: " + Clean(path) + ", saved " + File.GetLastWriteTime(path).ToString("yyyy-MM-dd HH:mm:ss");
    }
}
