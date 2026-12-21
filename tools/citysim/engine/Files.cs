// CITYSIM: an editor job writes its reports beside the project's Assets folder. Here that folder is a checkout or a shared sandbox, so
// nothing may be written there: every file call of the game's code goes through this class. A path inside a project root is written
// under OutRoot instead (same relative path), and read from there first when it is there.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace CitySim
{
    public static class Files
    {
        /// <summary>Where a job's own files go (null: the project roots are written as they are - not used).</summary>
        public static string OutRoot;
        static string Rel(string p)
        {
            if (string.IsNullOrEmpty(p) || OutRoot == null) return null; string f; try { f = Path.GetFullPath(p); } catch (Exception) { return null; }
            foreach (var r in Assets.Roots) { var q = Path.GetFullPath(r).TrimEnd('\\', '/'); if (f.Length > q.Length + 1 && f.StartsWith(q, StringComparison.OrdinalIgnoreCase) && (f[q.Length] == '\\' || f[q.Length] == '/')) return f.Substring(q.Length + 1); if (string.Equals(f, q, StringComparison.OrdinalIgnoreCase)) return ""; }
            return null;
        }
        static string W(string p) { var r = Rel(p); if (r == null) return p; var o = Path.Combine(OutRoot, r); Directory.CreateDirectory(Path.GetDirectoryName(o)); return o; }
        static string WDir(string p) { var r = Rel(p); return r == null ? p : Path.Combine(OutRoot, r); }
        /// <summary>For reading: the job's own copy first, then the checkout, then the sandbox.</summary>
        static string R(string p)
        {
            var r = Rel(p); if (r == null) return p; var o = Path.Combine(OutRoot, r); if (File.Exists(o) || Directory.Exists(o)) return o;
            foreach (var q in Assets.Roots) { var f = Path.Combine(q, r); if (File.Exists(f) || Directory.Exists(f)) return f; } return p;
        }
        const string F = "System.IO.File", D = "System.IO.Directory";
        [Native(F, "WriteAllText")] public static void WriteAllText(string p, string s) => File.WriteAllText(W(p), s);
        [Native(F, "WriteAllText")] public static void WriteAllText(string p, string s, Encoding e) => File.WriteAllText(W(p), s, e);
        [Native(F, "WriteAllBytes")] public static void WriteAllBytes(string p, byte[] b) => File.WriteAllBytes(W(p), b);
        [Native(F, "WriteAllLines")] public static void WriteAllLines(string p, string[] l) => File.WriteAllLines(W(p), l);
        [Native(F, "WriteAllLines")] public static void WriteAllLines(string p, IEnumerable<string> l) => File.WriteAllLines(W(p), l);
        [Native(F, "AppendAllText")] public static void AppendAllText(string p, string s) => File.AppendAllText(W(p), s);
        [Native(F, "Create")] public static FileStream Create(string p) => File.Create(W(p));
        [Native(F, "Open")] public static FileStream Open(string p, FileMode m) => File.Open(m == FileMode.Open ? R(p) : W(p), m);
        [Native("System.IO.FileStream", ".ctor")] public static FileStream NewStream(string p, FileMode m, FileAccess a, FileShare s, int n) => new FileStream(a == FileAccess.Read ? R(p) : W(p), m, a, s, n);
        [Native("System.IO.StreamWriter", ".ctor")] public static StreamWriter NewWriter(string p) => new StreamWriter(W(p));
        [Native("System.IO.StreamWriter", ".ctor")] public static StreamWriter NewWriter(string p, bool append) => new StreamWriter(W(p), append);
        [Native("System.IO.StreamWriter", ".ctor")] public static StreamWriter NewWriter(string p, bool append, Encoding e) => new StreamWriter(W(p), append, e);
        /// <summary>A file of the project itself is never deleted or moved: only the job's own copy under OutRoot.</summary>
        [Native(F, "Delete")] public static void Delete(string p) { var w = WDir(p); if (File.Exists(w)) File.Delete(w); }
        [Native(F, "Move")] public static void Move(string a, string b) { var s = R(a); if (Rel(a) != null && s != WDir(a)) File.Copy(s, W(b), true); else File.Move(s, W(b)); }
        [Native(F, "Copy")] public static void Copy(string a, string b) => File.Copy(R(a), W(b));
        [Native(F, "Copy")] public static void Copy(string a, string b, bool over) => File.Copy(R(a), W(b), over);
        [Native(F, "Exists")] public static bool Exists(string p) => File.Exists(R(p));
        [Native(F, "ReadAllText")] public static string ReadAllText(string p) => File.ReadAllText(R(p));
        [Native(F, "ReadAllLines")] public static string[] ReadAllLines(string p) => File.ReadAllLines(R(p));
        [Native(F, "ReadLines")] public static IEnumerable<string> ReadLines(string p) => File.ReadLines(R(p));
        [Native(F, "ReadAllBytes")] public static byte[] ReadAllBytes(string p) => File.ReadAllBytes(R(p));
        [Native(F, "OpenRead")] public static FileStream OpenRead(string p) => File.OpenRead(R(p));
        [Native(F, "GetLastWriteTimeUtc")] public static DateTime GetLastWriteTimeUtc(string p) => File.GetLastWriteTimeUtc(R(p));
        [Native(F, "GetLastWriteTime")] public static DateTime GetLastWriteTime(string p) => File.GetLastWriteTime(R(p));
        [Native("System.IO.FileInfo", ".ctor")] public static FileInfo NewInfo(string p) => new FileInfo(R(p));
        [Native(D, "CreateDirectory")] public static DirectoryInfo CreateDirectory(string p) => Directory.CreateDirectory(WDir(p));
        [Native(D, "Exists")] public static bool DirExists(string p) => Directory.Exists(R(p));
        [Native(D, "Delete")] public static void DirDelete(string p, bool all) { var w = WDir(p); if (Rel(p) == null || w != p) if (Directory.Exists(w)) Directory.Delete(w, all); }
        [Native(D, "GetFiles")] public static string[] GetFiles(string p, string q) => Directory.GetFiles(R(p), q);
    }
}
