using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE OPEN-FLOOR COPIES OF A SHELL (UNDER THE CAR: REAL PARTS; InspectionGear.cs, InspectionKit.cs). On the hoist, on its roof or with a
    /// wheel off the car is drawn with them: its own body without painted floor, tub liner and modeled pipe. They are made FROM the shell, so a
    /// new shell needs new ones (with the old ones the car would turn back into the old model on the hoist). Which faces go:
    /// tools/carmodels/floorcut.py, floor*.txt beside the converted delivery. Run after CarModelBaker.
    /// The assets keep their ids; the kit's parts are not touched.
    /// </summary>
    public static class RunningGearCut
    {
        static readonly string[] Poses = { "", "_lampsup", "_open", "_open_up" };

        /// <summary>Null on success.</summary>
        public static string Bake(string key, string converted, out string told)
        {
            told = "";
            string file = "Assets/PSXRacing/Resources/RunningGearHD/" + key + ".prefab", art = "Assets/PSXRacing/Art/RunningGearHD/" + key + "/";
            var def = CarModelLibrary.Load(key);
            var shells = new[] { def.bodyMesh, def.lampsUpMesh, def.bodyOpenMesh, def.bodyOpenUpMesh };
            var made = new Mesh[4];
            for (int i = 0; i < 4; i++)
            {
                if (!shells[i] || !shells[i].isReadable || shells[i].subMeshCount != 1) return Poses[i] + ": no readable shell of one material";
                string list = Path.Combine(Path.GetDirectoryName(Application.dataPath), "tools/carmodels/converted", converted, "floor" + Poses[i] + ".txt");
                var faces = File.ReadAllLines(list).Select(l => l.Split(' ').Select(s => float.Parse(s, CultureInfo.InvariantCulture)).ToArray()).ToArray();
                var at = new Dictionary<Vector3Int, List<int>>();
                for (int f = 0; f < faces.Length; f++) { var k = Cell(faces[f][0], faces[f][1], faces[f][2]); if (!at.TryGetValue(k, out var o)) at[k] = o = new List<int>(); o.Add(f); }
                var v = shells[i].vertices; var t = shells[i].triangles; var keep = new List<int>(t.Length); var used = new bool[faces.Length]; int gone = 0;
                for (int k = 0; k < t.Length; k += 3)
                {
                    Vector3 a = v[t[k]], b = v[t[k + 1]], c = v[t[k + 2]], mid = (a + b + c) / 3f, n = Vector3.Cross(b - a, c - a).normalized;
                    int hit = -1; float best = 6e-5f; var cell = Cell(mid.x, mid.y, mid.z);
                    for (int q = 0; q < 27; q++)
                        if (at.TryGetValue(cell + new Vector3Int(q % 3 - 1, q / 3 % 3 - 1, q / 9 - 1), out var near))
                            foreach (int f in near)
                            {
                                if (used[f] || n.x * faces[f][3] + n.y * faces[f][4] + n.z * faces[f][5] < -0.2f) continue;   // (its other side is a face of its own)
                                float d = (new Vector3(faces[f][0], faces[f][1], faces[f][2]) - mid).magnitude; if (d < best) { best = d; hit = f; }
                            }
                    if (hit >= 0) { used[hit] = true; gone++; continue; }
                    keep.Add(t[k]); keep.Add(t[k + 1]); keep.Add(t[k + 2]);
                }
                told += $"{Poses[i],-9} {gone} of {faces.Length} floor faces out, {keep.Count / 3} stay\n";
                if (gone != faces.Length) return Poses[i] + $": {faces.Length - gone} of the listed faces are not in the shell (floorcut.py run on another export?)";
                var m = UnityEngine.Object.Instantiate(shells[i]); m.name = "Cutaway" + Poses[i]; m.SetTriangles(keep, 0, false);
                string path = art + m.name + ".asset"; var old = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if (old) { EditorUtility.CopySerialized(m, old); EditorUtility.SetDirty(old); UnityEngine.Object.DestroyImmediate(m); made[i] = old; }
                else { AssetDatabase.CreateAsset(m, path); made[i] = m; }
            }
            var root = PrefabUtility.LoadPrefabContents(file);
            try
            {
                var kit = root.GetComponent<InspectionKit>();
                bool same = kit.closed != null && kit.cutaway != null && kit.closed.SequenceEqual(shells) && kit.cutaway.SequenceEqual(made);
                told += same ? "the kit already names these shells\n" : "the kit named other shells: set\n";
                if (!same) { kit.closed = shells; kit.cutaway = made; PrefabUtility.SaveAsPrefabAsset(root, file); }
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            AssetDatabase.SaveAssets();
            return null;
        }

        /// <summary>The lines of every shell with a driver; this car's goes into People/Drivers.Table.cs by hand.</summary>
        static string Driver()
        {
            Environment.SetEnvironmentVariable("PSX_DRV_PARTS", "panes"); DriverShots.Run();
            string t = File.ReadAllText(Path.Combine(Path.GetDirectoryName(Application.dataPath), "Screenshots", "drivers", "drivers.txt"));
            return t.Contains("FAIL") || !t.Contains("TABLE") ? "FAIL see Screenshots/drivers/drivers.txt" : "the row: Screenshots/drivers/drivers.txt, TABLE";
        }

        /// <summary>The shells of PSX_SWAP_ALSO alone (and, asked for by PSX_SWAP_STEPS, the driver's lines), no exit.</summary>
        public static void BakeAlso()
        {
            CarModelBaker.BakeKeys((Environment.GetEnvironmentVariable("PSX_SWAP_ALSO") ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries));
            File.WriteAllLines(Path.Combine(Path.GetDirectoryName(Application.dataPath), "PSXRacing_bakealso.txt"), CarModelBaker.LastLog);
            if (("," + Environment.GetEnvironmentVariable("PSX_SWAP_STEPS") + ",").Contains(",hd,")) Debug.Log("[CarSwap] hd: " + (CarHDTool.Import(out int n) ?? n + " sets"));
            if (("," + Environment.GetEnvironmentVariable("PSX_SWAP_STEPS") + ",").Contains(",cut,")) { string e = Bake(Environment.GetEnvironmentVariable("PSX_SWAP_KEY"), Environment.GetEnvironmentVariable("PSX_SWAP_DIR"), out string told); Debug.Log("[CarSwap] cut: " + told + (e ?? "ok")); }
            if (("," + Environment.GetEnvironmentVariable("PSX_SWAP_STEPS") + ",").Contains(",driver,")) Debug.Log("[CarSwap] driver: " + Driver());
        }

        /// <summary>The start script asks for the memory back (the file PSX_END_FLAG names is there): a long job ends before its next step.</summary>
        internal static bool EndSoon { get { string f = Environment.GetEnvironmentVariable("PSX_END_FLAG"); return !string.IsNullOrEmpty(f) && File.Exists(f); } }

        static Vector3Int Cell(float x, float y, float z) => new Vector3Int(Mathf.RoundToInt(x * 2000f), Mathf.RoundToInt(y * 2000f), Mathf.RoundToInt(z * 2000f));

        /// <summary>
        /// ONE CAR'S NEW SHELL, EVERYTHING THAT IS MEASURED OFF IT, in one go: the shell itself, its HD set, the arches, mirrors, cockpit fit,
        /// chase silhouette, open floors. The tables are written whole; what is not this car's has to come out as it was (git diff).
        /// PSX_SWAP_KEY, PSX_SWAP_DIR (the folder under tools/carmodels/converted), PSX_CAR_HD_SRC; PSX_SWAP_STEPS names the ones to run,
        /// PSX_SWAP_ALSO more shells to bake,
        /// PSX_SWAP_FROM a folder of files to lay over the project first.
        /// Log: PSXRacing_carswap.txt.
        /// </summary>
        public static void SwapBatch()
        {
            string key = Environment.GetEnvironmentVariable("PSX_SWAP_KEY"), dir = Environment.GetEnvironmentVariable("PSX_SWAP_DIR");
            string steps = Environment.GetEnvironmentVariable("PSX_SWAP_STEPS"); if (string.IsNullOrEmpty(steps)) steps = "shell,hd,arch,mirror,cockpit,chase,cut,driver";
            var log = new List<string>(); bool ok = true; string outFile = Path.Combine(Path.GetDirectoryName(Application.dataPath), "PSXRacing_carswap.txt");
            void Step(string name, Func<string> work)
            {
                if (!steps.Split(',').Contains(name)) return;
                if (EndSoon) { ok = false; log.Add("== " + name + ": not run, told to end"); File.WriteAllLines(outFile, log); return; }
                var sw = System.Diagnostics.Stopwatch.StartNew(); string r;
                try { r = work(); } catch (Exception e) { r = "FAIL " + e; }
                if (r.Contains("FAIL")) ok = false;
                log.Add($"== {name} ({sw.Elapsed.TotalSeconds:0} s)\n{r}"); File.WriteAllLines(outFile, log);
            }
            string from = Environment.GetEnvironmentVariable("PSX_SWAP_FROM");   // (a folder laid over the project first: the new files, after pictures of the old car)
            if (!string.IsNullOrEmpty(from))
            {
                string root = Path.GetDirectoryName(Application.dataPath); int n = 0;
                foreach (var f in Directory.GetFiles(from, "*", SearchOption.AllDirectories)) { string to = Path.Combine(root, f.Substring(from.Length).TrimStart('\\', '/')); Directory.CreateDirectory(Path.GetDirectoryName(to)); File.Copy(f, to, true); File.SetLastWriteTimeUtc(to, DateTime.UtcNow); n++; }
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport); log.Add(n + " files laid over the project");
            }
            void Set(string n, string v) => Environment.SetEnvironmentVariable(n, v);
            Step("shell", () => { CarModelBaker.BakeKeys((key + "," + Environment.GetEnvironmentVariable("PSX_SWAP_ALSO")).Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)); return string.Join("\n", CarModelBaker.LastLog); });
            Step("hd", () => { string e = CarHDTool.Import(out int n); return e == null ? n + " sets" : "FAIL " + e; });
            Step("arch", () => { ArchProbe.Bake(); ArchProbe.BakeExact(); return "ok"; });
            Step("mirror", () => { Set("PSX_DOORMIRROR_EMIT", "1"); DoorMirrorProbe.Run(); return "ok"; });
            Step("cockpit", () => { Set("PSX_COCKPITFIT_EMIT", "1"); CockpitFitProbe.Menu(); return "ok"; });
            Step("chase", () => { Set("PSX_CAMFRAME_EMIT", "1"); Set("PSX_CAMFRAME_PNG", "0"); Set("PSX_CAMFRAME_CARS", key); CamFrameProbe.Run(); return "ok"; });
            Step("cut", () => { string e = Bake(key, dir, out string told); return told + (e == null ? "ok" : "FAIL " + e); });
            Step("driver", Driver);
            log.Add(ok ? "SWAP OK" : "SWAP FAILED"); File.WriteAllLines(outFile, log);
            EditorApplication.Exit(ok ? 0 : 1);
        }
    }
}
