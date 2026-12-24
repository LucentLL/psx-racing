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

        /// <summary>One sitting at the card: PSX_ENV_STEPS = build,look,pages,survey in that order of the list.</summary>
        public static void Steps()
        {
            foreach (var s in Env("PSX_ENV_STEPS", "build,look").Split(','))
            {
                var t0 = System.DateTime.Now;
                try
                {
                    if (s == "build") EnvRoomBuilder.Build();
                    else if (s == "panos") EnvRoomBuilder.Panos();
                    else if (s == "look") Look();
                    else if (s == "pages") Pages();
                    else if (s == "pagesold") { bool keep = EnvRoom.On; EnvRoom.On = false; try { Pages(); } finally { EnvRoom.On = keep; } }
                    else if (s == "survey") EnvRoomSurvey.Run();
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
                    foreach (var id in Env("PSX_ENV_CARS", "subaru_impreza_sedan_wrx_sti__gc___94").Split(','))
                    {
                        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                        var cgo = new GameObject("canvas", typeof(Canvas));
                        var panel = new GameObject("panel").AddComponent<RectTransform>();
                        panel.SetParent(cgo.transform, false); panel.sizeDelta = new Vector2(w, h);
                        var v = new GameObject("viewer").AddComponent<CarViewer>();
                        v.RoomFor = () => room == "none" ? null : room;
                        var spec = CarCatalog.Get(id);
                        if (spec == null) { Debug.LogError("[EnvRooms] no car " + id); continue; }
                        v.Show(spec);
                        foreach (var hs in Env("PSX_ENV_HOURS", "2,4,6").Split(','))
                        {
                            CarViewer.PreviewHour = int.Parse(hs.TrimEnd('c')); CarViewer.PreviewCover = hs.EndsWith("c") ? 1f : 0f;
                            foreach (Transform c in panel) Object.DestroyImmediate(c.gameObject);
                            v.AttachStudio(panel);
                            v.RenderNow();
                            Save(v.StudioTexture, $"{Out}/look_{room}_{hs}_{id}.png");
                        }
                        if (v.Room != null) Debug.Log($"[EnvRooms] look {room}: exposure {v.Room.Exposure:F2} key {v.Room.CarKey} side {v.Room.CarSide} up {v.Room.CarUp}");
                        else Debug.Log("[EnvRooms] look " + room + ": NO ROOM (the black stage)");
                    }
            }
            finally { CarViewer.PreviewHour = -1; LifeSimManager.UseCareerSave(); }
            Debug.Log("[EnvRooms] LOOK DONE");
        }

        public static readonly (string name, int w, int h)[] Sizes = { ("1080", 1920, 1080), ("4k", 3840, 2160), ("phone", 2400, 1080) };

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
                CarMarket.RefreshLot(st);
                var which = Env("PSX_ENV_PAGES", "dealer,viewing,service,site").Split(',');
                foreach (var hs in Env("PSX_ENV_HOURS", "2,6").Split(','))
                {
                    CarViewer.PreviewHour = int.Parse(hs.TrimEnd('c')); CarViewer.PreviewCover = hs.EndsWith("c") ? 1f : 0f;
                    st.slotIndex = LifeRules.SlotOfHour(CarViewer.PreviewHour);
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
                        else if (p == "service") LifeHomePreview.Shoot(Out, label, "service", garageCar: st.activeCar, sizes: Sizes, probe: NavScrollPreview_);
                        else if (p == "site")
                        {
                            LifeHomeScreen.PcOnline = true;
                            LifeHomePreview.Shoot(Out, label, "computer", sizes: new[] { Sizes[0] }, fields: new (string, object)[] { ("pcView", "site"), ("pcPlace", "dealer"), ("pcCarShow", 0) }, probe: NavScrollPreview_);
                            LifeHomeScreen.PcOnline = false;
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
