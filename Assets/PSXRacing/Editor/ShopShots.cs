using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using PSXRacing.Devices;
using PSXRacing.LifeSim;
using PSXRacing.Props;
using PSXRacing.Town;
using Object = UnityEngine.Object;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE COMPUTER AT TONY'S (shop145-1225), pictured outside play mode: on the modelled machine and filling the window, with a
    /// quiet counter, a first order, a shift half done, and more orders than one page holds. The roads, the doors and the shop's
    /// place are the town builder's own numbers (PSXRacingBuilder.HomeEndRoads and its plots); no town scene is needed. Every
    /// word is measured: whole, on its button or its sheet, over no other word. Career of its own (UseScratchSave).
    ///   PSX_DESKSHOTS_OUT = folder   -executeMethod PSXRacing.EditorTools.ShopShots.Run   (no -quit)
    /// </summary>
    public static class ShopShots
    {
        const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static;

        static object Built(string name, params object[] args)
        {
            var t = typeof(PSXRacingBuilder);
            foreach (var f in t.GetFields(Any)) if (f.Name == name) return f.IsLiteral ? f.GetRawConstantValue() : f.GetValue(null);
            foreach (var p in t.GetProperties(Any)) if (p.Name == name) return p.GetValue(null);
            foreach (var m in t.GetMethods(Any)) if (m.Name == name && m.GetParameters().Length == args.Length) return m.Invoke(null, args);
            throw new Exception("the builder has no " + name);
        }

        /// <summary>A town with roads, doors and a kerb, and nothing to see.</summary>
        static TownWorld Town()
        {
            var go = new GameObject("TownForPictures");
            go.SetActive(false);
            var w = go.AddComponent<TownWorld>();
            var roads = new object[2];
            foreach (var m in typeof(PSXRacingBuilder).GetMethods(Any)) if (m.Name == "HomeEndRoads") m.Invoke(null, roads);
            w.roadPoints = (Vector2[])roads[0];
            w.roadRuns = (int[])roads[1];
            var doors = new List<Transform>(); var names = new List<string>();
            float street = Convert.ToSingle(Built("HomeStreetX")), across = Convert.ToSingle(Built("NbGarageFaceOut")) - 2f, end = Convert.ToSingle(Built("NbStreetEnd"));
            for (int i = 0; i < 8; i++)
            {
                float z = Convert.ToSingle(Built("NbPlotZ", i));
                if (z < end + 12f) break;
                foreach (int side in new[] { -1, 1 })
                {
                    var d = new GameObject("DropDoor").transform;
                    d.SetParent(go.transform, false);
                    d.position = (Vector3)Built("HomeEndToWorld", new Vector3(street + side * across, 1f, z - side * 1.6f));
                    doors.Add(d);
                    names.Add(100 + 12 * i + (side < 0 ? 1 : 2) + " " + TownLayout.StreetShort);
                }
            }
            w.dropDoors = doors.ToArray();
            w.dropNames = names.ToArray();
            var kerb = new GameObject("Kerb").transform;
            kerb.SetParent(go.transform, false);
            kerb.position = new Vector3(-14f, 0.35f, -8.5f);
            w.pizzaKerb = kerb;
            return w;
        }

        /// <summary>That many orders of the shift: all but the last are over; the last waits or is aboard.</summary>
        static void Shift(TownWorld w, int n, bool aboard, int business = -1)
        {
            PizzaRun.EndShift();
            var find = typeof(TownWorld).GetMethod("FindDoor", Any);
            for (int i = 0; i < n; i++)
            {
                int boxes = 1 + i % 3;
                var o = new PizzaRun.Order { number = i + 1, toppings = LifeRules.RollOrderToppings(boxes), bottles = i % 3, pay = 8 + 3 * i, club = "", place = i == business ? "junkyard" : "" };
                find.Invoke(w, new object[] { o });
                o.state = i < n - 1 ? (i == 2 ? PizzaRun.OrderState.Lost : PizzaRun.OrderState.Done) : aboard ? PizzaRun.OrderState.Out : PizzaRun.OrderState.Up;
                o.seconds = 74f + 9f * i; o.tip = 3 + i;
                PizzaRun.Orders.Add(o);
            }
            PizzaRun.ShiftOn = n > 0;
        }

        public static void Run()
        {
            DeskShots.faults = 0;
            System.IO.Directory.CreateDirectory(DeskShots.OutDir);
            LifeSimManager.UseScratchSave("ShopShots");
            bool model = PcModel.On, stage = PcModel.EditStage, night = LifeHomeScreen.PcNight, on = ShopScreen.On;
            string pick = DeskShots.Env("PSX_DESKSHOTS_ONLY", "");
            try
            {
                ShopScreen.On = true;
                var s = DeskShots.Career();
                string clean = JsonUtility.ToJson(s);
                foreach (var (label, orders, aboard, dark, business) in new[] { ("shop_first", 1, false, false, -1), ("shop_none", 0, false, false, -1), ("shop_shift", 5, true, true, 4), ("shop_long", 11, false, false, 10) })
                    foreach (var (size, w, h, crt) in new[] { ("crt4k", 3840, 2160, true), ("crt1080", 1920, 1080, true), ("crt43", 1440, 1080, true), ("wide", 1920, 1080, false), ("phone", 2400, 1080, false), ("tablet", 1440, 1080, false) })
                    {
                        if (pick.Length > 0 && !label.Contains(pick)) continue;
                        if (label != "shop_first" && size != "crt1080" && size != "phone") continue;
                        JsonUtility.FromJsonOverwrite(clean, LifeSimManager.State);
                        LifeHomeScreen.PcNight = dark;
                        DeskShots.Say(label + " " + size);
                        try { One(label + "_" + size, orders, aboard, business, w, h, crt); }
                        catch (Exception e) { DeskShots.Fault(label + " " + size + " THREW " + (e.InnerException ?? e)); }
                        MenuKit.ScreenSizeOverride = Vector2.zero;
                    }
                Ways();
            }
            catch (Exception e) { DeskShots.Fault("RUN THREW " + e); }
            finally
            {
                PcModel.On = model; PcModel.EditStage = stage; LifeHomeScreen.PcNight = night; ShopScreen.On = on;
                MenuKit.ScreenSizeOverride = Vector2.zero;
                PizzaRun.EndShift();
            }
            DeskShots.Say(DeskShots.faults == 0 ? "NO FAULTS" : DeskShots.faults + " FAULTS");
            EditorApplication.Exit(DeskShots.faults == 0 ? 0 : 1);
        }

        /// <summary>The way to every door of the street, in words, and no door without one.</summary>
        static void Ways()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var w = Town();
            for (int i = 0; i < w.dropDoors.Length; i++)
            {
                var steps = new List<RoadPlan.Step>();
                var at = new Vector2(w.dropDoors[i].position.x, w.dropDoors[i].position.z);
                var way = w.Roads().Way(w.ShopAt, at, steps);
                if (way.Count < 2) { DeskShots.Fault("no way to " + w.dropNames[i]); continue; }
                DeskShots.Say("   " + w.dropNames[i] + ": " + string.Join(" / ", RoadPlan.Words(steps, way, at)));
            }
        }

        static void One(string label, int orders, bool aboard, int business, int w, int h, bool crt)
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            MenuKit.ScreenSizeOverride = new Vector2(w, h);
            PcModel.On = crt; PcModel.EditStage = crt;
            RetroPcDevice.FillRows = h > 1200 ? 1728 : 1152;
            var town = Town();
            Shift(town, orders, aboard, business);
            var screen = new GameObject("ShopComputer").AddComponent<ShopScreen>();
            screen.world = town;
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 1 };
            Camera flat = null;
            try
            {
                if (orders == 0) PizzaRun.ShiftOn = false;
                screen.Open();
                if (crt)
                {
                    var stage = screen.Stage;
                    if (stage == null) { DeskShots.Fault(label + ": no machine"); return; }
                    stage.Camera.targetTexture = rt;
                    var chrome = stage.Chrome;
                    foreach (var t in chrome.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = DeviceStage.Layer;
                    chrome.renderMode = RenderMode.ScreenSpaceCamera;
                    chrome.worldCamera = stage.Camera;
                    chrome.planeDistance = 0.05f;
                    var cs = chrome.GetComponent<CanvasScaler>();
                    if (cs != null) { cs.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize; cs.scaleFactor = h / MenuKit.DesignHeight; }
                    var ctl = stage.Device.Root.GetComponent<RetroPcControls>();
                    foreach (string m in new[] { "Awake", "LateUpdate" }) ctl?.GetType().GetMethod(m, Any)?.Invoke(ctl, null);
                    Canvas.ForceUpdateCanvases();
                    Check(screen, label);
                    stage.Frame();
                    foreach (var d in Object.FindObjectsByType<DeskSpot>()) d.Paint();
                    if (stage.PictureOnWindow(out float pw, out float ph, out Rect seen))
                    {
                        DeskShots.Say("        the picture " + pw.ToString("0") + " x " + ph.ToString("0") + " px of " + w + " x " + h + (stage.Room == null ? ", NO ROOM" : stage.Room.PhoneWhole ? ", his phone is whole beside it" : ", no room for the phone"));
                        if (seen.xMin < 0f || seen.yMin < 0f || seen.xMax > w || seen.yMax > h) DeskShots.Fault(label + ": the picture runs off the window " + seen);
                        if (stage.Room == null || !stage.Room.Shop) DeskShots.Fault(label + ": this is not the shop's room");
                        else if (w * 9 >= h * 16 && !stage.Room.PhoneWhole) DeskShots.Fault(label + ": his phone is not whole in a wide window");
                    }
                    else DeskShots.Fault(label + ": the picture is not whole in view");
                    if (!DeskShots.Blind) stage.RenderNow();
                    stage.Camera.targetTexture = null;
                }
                else
                {
                    flat = new GameObject("PreviewCam").AddComponent<Camera>();
                    flat.clearFlags = CameraClearFlags.SolidColor;
                    flat.backgroundColor = Color.black;
                    flat.orthographic = true;
                    flat.targetTexture = rt;
                    var c = screen.Page;
                    c.renderMode = RenderMode.ScreenSpaceCamera; c.worldCamera = flat; c.planeDistance = 10f;
                    var cs = c.GetComponent<CanvasScaler>();
                    if (cs != null) { cs.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize; cs.scaleFactor = h / MenuKit.DesignHeight; }
                    Canvas.ForceUpdateCanvases();
                    MenuKit.Resharpen(c);
                    Canvas.ForceUpdateCanvases();
                    Check(screen, label);
                    if (!DeskShots.Blind) flat.Render();
                    flat.targetTexture = null;
                }
                DeskShots.Save(rt, System.IO.Path.Combine(DeskShots.OutDir, label + ".png"));
            }
            finally
            {
                if (ShopScreen.Up != null) ShopScreen.Up.Close();
                rt.Release();
                Object.DestroyImmediate(rt);
            }
        }

        static void Check(ShopScreen screen, string where)
        {
            var root = (RectTransform)screen.Page.transform.Find("ShopPage");
            if (root == null) { DeskShots.Fault(where + ": no page"); return; }
            if (!screen.SheetFits) DeskShots.Fault(where + ": the order's sheet does not hold its words");
            var words = new List<(Rect box, string text)>();
            foreach (var t in root.GetComponentsInChildren<Text>())
            {
                if (!t.isActiveAndEnabled || string.IsNullOrWhiteSpace(t.text)) continue;
                string s = t.text.Replace("\n", " ");
                if (t.fontSize < 17) DeskShots.Fault(where + ": type of " + t.fontSize + " units: \"" + s + "\"");
                if (!DeskShots.Glyphs(root, t, out var box)) { DeskShots.Fault(where + ": nothing drawn of \"" + s + "\""); continue; }
                if (!DeskShots.Inside(box, root.rect, 0.5f)) DeskShots.Fault(where + ": \"" + s + "\" leaves the page");
                for (var up = t.transform.parent; up != null && up != root; up = up.parent)
                    if ((up.name == "OrderSheet" || up.name == "RoadMap" || up.GetComponent<Selectable>() != null) && !DeskShots.Inside(box, DeskShots.In(root, (RectTransform)up), 1f))
                        DeskShots.Fault(where + ": \"" + s + "\" " + DeskShots.R(box) + " leaves " + up.name + " " + DeskShots.R(DeskShots.In(root, (RectTransform)up)));
                if (t.verticalOverflow == VerticalWrapMode.Truncate && t.cachedTextGenerator.characterCountVisible < t.text.Replace("\n", "").Length - 1) DeskShots.Fault(where + ": CUT \"" + s + "\"");
                foreach (var (b, other) in words)
                    if (Mathf.Min(b.xMax, box.xMax) - Mathf.Max(b.xMin, box.xMin) > 3f && Mathf.Min(b.yMax, box.yMax) - Mathf.Max(b.yMin, box.yMin) > 0.3f * Mathf.Min(b.height, box.height))
                        DeskShots.Fault(where + ": \"" + s + "\" over \"" + other + "\"");
                words.Add((box, s));
            }
            var keys = root.GetComponentsInChildren<Selectable>();
            for (int i = 0; i < keys.Length; i++)
            {
                var a = DeskShots.In(root, (RectTransform)keys[i].transform);
                if (!DeskShots.Inside(a, root.rect, 0.5f)) DeskShots.Fault(where + ": " + keys[i].name + " leaves the page");
                if (a.height < 44f && keys[i].name != "Btn_shop_x") DeskShots.Fault(where + ": " + keys[i].name + " is " + a.height.ToString("0") + " units high");
                for (int k = i + 1; k < keys.Length; k++) if (a.Overlaps(DeskShots.In(root, (RectTransform)keys[k].transform))) DeskShots.Fault(where + ": " + keys[i].name + " lies over " + keys[k].name);
                foreach (var (b, s) in words) if (b.Overlaps(a) && !DeskShots.Inside(b, a, 1f)) DeskShots.Fault(where + ": \"" + s + "\" runs into " + keys[i].name);
            }
        }
    }
}
