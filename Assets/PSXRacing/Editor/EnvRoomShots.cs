using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// PICTURES OF THE ROOMS (envpacks-1224) as the game draws them: Look() is the stage alone (one room, its hours, a car or two),
    /// Pages() the real menu pages on a career of their own, before (the black stage) and after.
    ///   PSX_ENV_OUT the folder   PSX_ENV_ROOMS   PSX_ENV_HOURS 2,4,6 (TimeOfDay)   PSX_ENV_CARS catalog ids   PSX_ENV_SIZE 1920x1080
    /// </summary>
    public static class EnvRoomShots
    {
        static string Env(string k, string d) { var v = System.Environment.GetEnvironmentVariable(k); return string.IsNullOrEmpty(v) ? d : v; }
        static string Out => Env("PSX_ENV_OUT", "Screenshots/envrooms");

        /// <summary>What the project knows of its scripts: how many files, how many of them are a script asset, how many of those have a class.</summary>
        static void Scripts(string when)
        {
            int files = 0, assets = 0, classes = 0; string first = null;
            foreach (var g in AssetDatabase.FindAssets("t:MonoScript", new[] { "Assets/PSXRacing/Scripts" }))
            {
                files++; string at = AssetDatabase.GUIDToAssetPath(g); var ms = AssetDatabase.LoadAssetAtPath<MonoScript>(at);
                if (ms == null) { first ??= at; continue; }
                assets++; if (ms.GetClass() != null) classes++;
            }
            const string One = "Assets/PSXRacing/Scripts/Rooms/EnvRoom.cs"; var one = AssetDatabase.LoadAssetAtPath<MonoScript>(One);
            Debug.Log($"[EnvRooms] scripts {when}: {files} files, {assets} assets, {classes} with a class, first without {first}; EnvRoom.cs guid {AssetDatabase.AssetPathToGUID(One)} "
                + $"type {AssetDatabase.GetMainAssetTypeAtPath(One)} asset {one != null} class {(one != null ? one.GetClass() : null)}");
            // (what the import wrote down of it: a script that is filed under no assembly, or a wrong one, finds no class)
            if (one != null)
            {
                var so = new SerializedObject(one); string P(string k) { var q = so.FindProperty(k); return q != null ? "'" + q.stringValue + "'" : "-"; }
                Debug.Log($"[EnvRooms] filed as class {P("m_ClassName")} in {P("m_Namespace")} of {P("m_AssemblyName")}; the compiler puts it into '{UnityEditor.Compilation.CompilationPipeline.GetAssemblyNameFromScriptPath(One)}'");
            }
            // (one type that cannot be loaded hides all the others of its assembly)
            var asm = typeof(EnvRoom).Assembly; string at2; try { at2 = asm.Location; } catch (System.Exception e) { at2 = e.Message; }
            try { Debug.Log($"[EnvRooms] assembly {asm.FullName} from {at2}: {asm.GetTypes().Length} types"); }
            catch (System.Reflection.ReflectionTypeLoadException e) { foreach (var x in e.LoaderExceptions) Debug.LogError("[EnvRooms] type not loaded: " + x.Message); }
            foreach (var x in System.AppDomain.CurrentDomain.GetAssemblies()) if (x.GetName().Name == asm.GetName().Name) Debug.Log("[EnvRooms] loaded: " + x.FullName + " same " + (x == asm));
        }

        static bool Linked()
        {
            var go = new GameObject("link test");
            try { var ms = MonoScript.FromMonoBehaviour(go.AddComponent<EnvRoom>()); return ms != null && !string.IsNullOrEmpty(AssetDatabase.GetAssetPath(ms)); }
            finally { Object.DestroyImmediate(go); }
        }

        /// <summary>One sitting at the card: PSX_ENV_STEPS = build,look,pages,survey in that order of the list.</summary>
        public static void Steps()
        {
            // (a Library can lose the link between a script and its file: every prefab saved then has lost its component, and every room and
            // car is missing. Said at once and not after a bake. PSX_ENV_RELINK=1 reads the scripts in again; it changes the project's Library.)
            Scripts("at the start");
            if (!Linked())
            {
                if (Env("PSX_ENV_RELINK", "0") == "1")
                {
                    AssetDatabase.ImportAsset("Assets/PSXRacing/Scripts", ImportAssetOptions.ImportRecursive | ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
                    Scripts("read in again");
                }
                Debug.LogError("[EnvRooms] FAIL scripts not linked in this session");
                if (Application.isBatchMode) EditorApplication.Exit(7);
                return;
            }
            foreach (var step in Env("PSX_ENV_STEPS", "build,look").Split(','))
            {
                // ("look@Showroom": this step, and those after it, for that room)
                // ("PSX_ENV_HOURS=0+2+6": that setting from here on)
                string s = step; int at = s.IndexOf('=');
                if (at > 0) { System.Environment.SetEnvironmentVariable(s.Substring(0, at), s.Substring(at + 1).Replace('+', ',')); continue; }
                at = s.IndexOf('@');
                if (at > 0) { System.Environment.SetEnvironmentVariable("PSX_ENV_ROOMS", s.Substring(at + 1).Replace('+', ',')); s = s.Substring(0, at); }
                var t0 = System.DateTime.Now;
                try
                {
                    if (s == "build") EnvRoomBuilder.Build();
                    else if (s == "panos") EnvRoomBuilder.Panos();
                    else if (s == "retouch") EnvRoomBuilder.Retouch();
                    else if (s == "look") Look();
                    else if (s == "pages") Pages();
                    else if (s == "pagesold") { bool keep = EnvRoom.On; EnvRoom.On = false; try { Pages(); } finally { EnvRoom.On = keep; } }
                    else if (s == "survey") EnvRoomSurvey.Run();
                    else if (s == "cost") Cost();
                    else if (s == "size") SizeInBuild();
                }
                catch (System.Exception e) { Debug.LogError("[EnvRooms] FAIL step " + s + ": " + e); }
                Debug.Log($"[EnvRooms] step {s}: {(System.DateTime.Now - t0).TotalMinutes:F1} min");
            }
        }

        static void Save(RenderTexture rt, string file)
        {
            var keep = RenderTexture.active;
            RenderTexture.active = rt;
            var t = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            t.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); t.Apply();
            RenderTexture.active = keep;
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllBytes(file, t.EncodeToPNG());
            Object.DestroyImmediate(t);
        }

        public static void Look()
        {
            var size = Env("PSX_ENV_SIZE", "1920x1080").Split('x');
            int w = int.Parse(size[0]), h = int.Parse(size[1]);
            LifeSimManager.UseScratchSave("envrooms");
            try
            {
                foreach (var room in Env("PSX_ENV_ROOMS", "Showroom").Split(','))
                    foreach (var want in Env("PSX_ENV_CARS", "subaru_impreza_sedan_wrx_sti__gc___94").Split(','))
                    {
                        // "id@red": the first of the model's colours with that in its name
                        int cut = want.IndexOf('@'); string id = cut > 0 ? want.Substring(0, cut) : want, colour = cut > 0 ? want.Substring(cut + 1) : null;
                        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                        var cgo = new GameObject("canvas", typeof(Canvas));
                        var panel = new GameObject("panel").AddComponent<RectTransform>();
                        panel.SetParent(cgo.transform, false); panel.sizeDelta = new Vector2(w, h);
                        var v = new GameObject("viewer").AddComponent<CarViewer>();
                        v.RoomFor = () => room == "none" ? null : room;
                        var spec = CarCatalog.Get(id);
                        if (spec == null) { Debug.LogError("[EnvRooms] no car " + id); continue; }
                        v.Show(spec);
                        if (colour != null)
                        {
                            var def = CarModelLibrary.LoadFor(spec);
                            int skin = System.Array.FindIndex(def.skinNames, n => n.ToLowerInvariant().Contains(colour.ToLowerInvariant()));
                            Debug.Log($"[EnvRooms] {id} colours: {string.Join(", ", def.skinNames)}; '{colour}' is {skin}");
                            if (skin < 0) continue;
                            v.Show(def, skin, CarModelLibrary.SpecGeometry.Of(spec));
                        }
                        foreach (var hs in Env("PSX_ENV_HOURS", "2,4,6").Split(','))
                        {
                            CarViewer.PreviewSeason = (int)System.Enum.Parse(typeof(Season), Env("PSX_ENV_SEASON", "Winter")); CarViewer.PreviewHour = int.Parse(hs.TrimEnd('c')); CarViewer.PreviewCover = hs.EndsWith("c") ? 1f : 0f;
                            foreach (Transform c in panel) Object.DestroyImmediate(c.gameObject);
                            v.AttachStudio(panel);
                            v.RenderNow();
                            // (a room that was asked for and is not there: no picture, or the black stage passes for it)
                            if (v.Room == null && room != "none") { Debug.LogError($"[EnvRooms] FAIL look {room}: NO ROOM"); continue; }
                            Save(v.StudioTexture, $"{Out}/look_{room}_{hs}_{id}{(colour != null ? "_" + colour : "")}.png");
                        }
                        if (v.Room != null) Debug.Log($"[EnvRooms] look {room}: exposure {v.Room.Exposure:F2} key {v.Room.CarKey} side {v.Room.CarSide} up {v.Room.CarUp}");
                        else Debug.Log("[EnvRooms] look " + room + ": NO ROOM (the black stage)");
                    }
            }
            finally { CarViewer.PreviewHour = -1; LifeSimManager.UseCareerSave(); }
            Debug.Log("[EnvRooms] LOOK DONE");
        }

        /// <summary>One frame of the stage at PSX_ENV_COSTSIZE (2572x1447), the black stage and each room by turns, the card waited for with a
        /// read-back; and what the room costs once: loading, its first picture.</summary>
        public static void Cost()
        {
            var size = Env("PSX_ENV_COSTSIZE", "2572x1447").Split('x');
            int w = int.Parse(size[0]), h = int.Parse(size[1]);
            var px = new Texture2D(1, 1, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };   // (it outlives the scenes)
            void Sync(CarViewer v) { var keep = RenderTexture.active; RenderTexture.active = v.StudioTexture; px.ReadPixels(new Rect(0, 0, 1, 1), 0, 0); px.Apply(); RenderTexture.active = keep; }
            LifeSimManager.UseScratchSave("envrooms");
            try
            {
                CarViewer.PreviewHour = TimeOfDay.Noon; CarViewer.PreviewCover = 0f;
                var line = new System.Text.StringBuilder($"[EnvRooms] COST at {w}x{h} on {SystemInfo.graphicsDeviceName}:");
                foreach (var room in ("none," + Env("PSX_ENV_ROOMS", "Showroom") + ",none").Split(','))
                {
                    EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                    EditorUtility.UnloadUnusedAssetsImmediate();
                    var cgo = new GameObject("canvas", typeof(Canvas));
                    var panel = new GameObject("panel").AddComponent<RectTransform>();
                    panel.SetParent(cgo.transform, false); panel.sizeDelta = new Vector2(w, h);
                    var v = new GameObject("viewer").AddComponent<CarViewer>();
                    v.RoomFor = () => room == "none" ? null : room;
                    v.Show(CarCatalog.Get(Env("PSX_ENV_CARS", "subaru_impreza_sedan_wrx_sti__gc___94").Split(',')[0]));
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    v.AttachStudio(panel);
                    double load = sw.Elapsed.TotalMilliseconds; sw.Restart();
                    v.RenderNow(); Sync(v);
                    double first = sw.Elapsed.TotalMilliseconds;
                    for (int i = 0; i < 10; i++) { v.RenderNow(); Sync(v); }
                    var ms = new System.Collections.Generic.List<double>();
                    for (int i = 0; i < 60; i++) { sw.Restart(); v.TurnBy(1f); v.Tick(i * 0.016f, 0.016f); v.RenderNow(); Sync(v); ms.Add(sw.Elapsed.TotalMilliseconds); }
                    ms.Sort();
                    line.Append($" {room} {ms[30]:F2} ms (middle of 60; fastest {ms[0]:F2}, a tenth under {ms[6]:F2}, worst {ms[59]:F2}), brought in {load:F0} ms, first picture {first:F0} ms, picture {v.StudioTexture.width}x{v.StudioTexture.height};");
                    if (v.Room != null)
                    {
                        // the room twice: as the camera sees it, and once more without its floors for the floor's mirror
                        int draws = 0, again = 0; long tris = 0, trisAgain = 0, mem = 0;
                        var seen = new System.Collections.Generic.HashSet<Texture>();
                        foreach (var r in v.Room.GetComponentsInChildren<MeshRenderer>())
                        {
                            var m = r.GetComponent<MeshFilter>().sharedMesh; long t = 0;
                            for (int i = 0; i < m.subMeshCount; i++) t += m.GetIndexCount(i) / 3;
                            draws += r.sharedMaterials.Length; tris += t;
                            if (System.Array.IndexOf(v.Room.floors, r) < 0) { again += r.sharedMaterials.Length; trisAgain += t; }
                            foreach (var mat in r.sharedMaterials) foreach (int id in mat.GetTexturePropertyNameIDs())
                            { var tex = mat.GetTexture(id); if (tex != null && seen.Add(tex)) mem += UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(tex); }
                        }
                        line.Append($" (room: {draws} draws and {tris} triangles, for the floor's mirror {again} and {trisAgain} more; {seen.Count} maps {mem / 1048576f:F1} MB in this editor);");
                    }
                }
                Debug.Log(line.ToString());
            }
            finally { CarViewer.PreviewHour = -1; LifeSimManager.UseCareerSave(); }
        }

        /// <summary>What the rooms add to a build: a bundle of nothing but them, packed as the player packs its data (LZ4).</summary>
        public static void SizeInBuild()
        {
            string dir = Path.Combine(Path.GetTempPath(), "psx_envrooms_size"); Directory.CreateDirectory(dir);
            foreach (var room in Env("PSX_ENV_ROOMS", "Showroom").Split(','))
            {
                var b = new AssetBundleBuild { assetBundleName = "room_" + room.ToLowerInvariant(), assetNames = new[] { $"{EnvRoomBuilder.Res}/{room}.prefab" } };
                BuildPipeline.BuildAssetBundles(dir, new[] { b }, BuildAssetBundleOptions.ChunkBasedCompression, BuildTarget.StandaloneWindows64);
                Debug.Log($"[EnvRooms] SIZE {room}: {new FileInfo(Path.Combine(dir, b.assetBundleName)).Length / 1048576f:F1} MB in a build");
            }
            Directory.Delete(dir, true);
        }

        /// <summary>PSX_ENV_PAGESIZES: which of them (1080, tablet, phone when not said; 4k).</summary>
        public static (string name, int w, int h)[] Sizes => System.Array.FindAll(
            new[] { ("1080", 1920, 1080), ("4k", 3840, 2160), ("tablet", 1440, 1080), ("phone", 2400, 1080) },
            z => System.Array.IndexOf(Env("PSX_ENV_PAGESIZES", "1080,tablet,phone").Split(','), z.Item1) >= 0);

        /// <summary>A day with an open sky at noon and at night.</summary>
        static bool Fair(int day)
        {
            foreach (int h in new[] { TimeOfDay.Noon, TimeOfDay.Night })
            {
                var w = Seasons.At(day, h, "Charlotte");
                if (w.sky != SkyKind.Clear || w.precip != PrecipKind.None || w.snowDepthCm > 0.5f) return false;
            }
            return true;
        }

        /// <summary>The pages with a car on the stage, on a scratch career; PSX_ROOMS=0 gives the same pages as they were.</summary>
        public static void Pages()
        {
            LifeSimManager.UseScratchSave("envrooms");
            string tag = EnvRoom.On ? "new" : "old";
            try
            {
                LifeSimManager.StartNewGame("VINCE", 25, LifeRules.DefaultJobIndex);
                var st = LifeSimManager.State;
                st.cars.Clear();
                foreach (var (id, cond, miles) in new[] { ("subaru_impreza_sedan_wrx_sti__gc___94", 81, 38000f), ("honda_civic_sir_ii__eg___91", 55, 120000f) })
                {
                    var spec = CarCatalog.Get(id);
                    if (spec != null) CarMarket.MakeOwnedCar(st, spec, cond, miles, spec.price);
                }
                st.activeCar = st.cars[0].id;
                st.money = 24000;
                st.blInvited = true;   // (the rivals' page has a stage)
                CarMarket.RefreshLot(st);
                var which = Env("PSX_ENV_PAGES", "dealer,viewing,service,site").Split(',');
                foreach (var hs in Env("PSX_ENV_HOURS", "2,6").Split(','))
                {
                    // the career's own clock and weather, as in the game; PSX_ENV_DAY picks a day with another sky
                    CarViewer.PreviewHour = -1;
                    st.slotIndex = LifeRules.SlotOfHour(int.Parse(hs.TrimEnd('c')));
                    string dayWant = Env("PSX_ENV_DAY", "");
                    if (dayWant == "clear") { st.day = 1; while (st.day < 90 && !Fair(st.day)) st.day++; }
                    else if (dayWant != "") st.day = int.Parse(dayWant);
                    var sky = Seasons.At(st.day, TimeOfDay.ForSlot(st.slotIndex, st.day), "Charlotte");
                    Debug.Log($"[EnvRooms] pages, day {st.day} hour {TimeOfDay.ForSlot(st.slotIndex, st.day)}: {sky.sky} {sky.precip}");
                    LifeSimManager.Save();
                    foreach (var p in which)
                    {
                        string label = $"page_{p}_{hs}_{tag}";
                        if (p == "dealer")
                            for (int i = 0; i < Mathf.Min(3, st.dealerLot.Count); i++)
                                LifeHomePreview.Shoot(Out, label + i, "dealer", sizes: i == 0 ? Sizes : new[] { Sizes[0] }, fields: new[] { ("dealerShow", (object)i) }, probe: NavScrollPreview_);
                        else if (p == "viewing" && st.dealerLot.Count > 0)
                        {
                            var v = Viewings.Open(st, st.dealerLot[0], "lot");
                            st.activeViewing = v.key; LifeSimManager.Save();
                            LifeHomePreview.Shoot(Out, label, "viewing", sizes: Sizes, probe: NavScrollPreview_);
                            st.activeViewing = ""; LifeSimManager.Save();
                        }
                        else if (p == "site")
                        {
                            LifeHomeScreen.PcOnline = true;
                            LifeHomePreview.Shoot(Out, label, "computer", sizes: new[] { Sizes[0] }, fields: new (string, object)[] { ("pcView", "site"), ("pcPlace", "dealer"), ("pcCarShow", 0) }, probe: NavScrollPreview_);
                            LifeHomeScreen.PcOnline = false;
                        }
                        // garage (MY CARS), carmenu, repairs, inspect, rivals: the tab as it opens, with his car
                        // "@shop" the car stands at the mechanic's and he with it; "@towed" it stands there and he is at home; "@other" the same,
                        // but the page is his second car's, at home; "@dealer" it stands in the dealer's yard
                        else
                        {
                            int cut = p.IndexOf('@'); string page = cut < 0 ? p : p.Substring(0, cut), where = cut < 0 ? "" : p.Substring(cut + 1);
                            label = $"page_{page}{(where != "" ? "_" + where : "")}_{hs}_{tag}";
                            st.cars[0].standAt = where == "" ? "" : where == "dealer" ? "dealer" : "mechanic";
                            if (where == "shop") HomeCalls.TaxiToPlace(st, Places.ById("mechanic"), "service");
                            LifeSimManager.Save();
                            try { LifeHomePreview.Shoot(Out, label, page, garageCar: where == "other" ? st.cars[1].id : st.cars[0].id, sizes: Sizes, probe: NavScrollPreview_); }
                            finally { if (where == "shop") HomeCalls.TaxiVisitOrd = -1; st.cars[0].standAt = ""; LifeSimManager.Save(); }
                        }
                    }
                }
            }
            finally { CarViewer.PreviewHour = -1; LifeSimManager.UseCareerSave(); MenuKit.ScreenSizeOverride = Vector2.zero; }
            Debug.Log("[EnvRooms] PAGES DONE " + tag);
        }

        static void NavScrollPreview_(LifeHomeScreen s, string where)
        {
            int n = NavScrollPreview.ReportControlOverlap(s.transform.root, where);
            var v = s.GetComponent<CarViewer>();
            Debug.Log($"[EnvRooms] page {where}: overlaps {n}, stage {(v != null && v.Studio ? v.StudioTexture.width + "x" + v.StudioTexture.height : "none")}, room {(v != null && v.Room != null ? v.Room.room : "none")}");
        }
    }
}
