using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor.SceneManagement;
using UnityEngine;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// garage154: the car in the garage as it stands - on its wheels, on stands, on the lift, without wheels - with an HD shell and another one,
    /// a tall one and a van; where every shell of the list is held; then played (DeskPlayCheck.Raised.cs): INSPECT from below on stands and on the
    /// lift, and what a frame of the page costs beside the page as it was. One editor start, no -quit, a picture device.
    /// </summary>
    public static partial class Garage153Shots
    {
        public static void Raised()
        {
            try { HeldTable(); RaisedPages(); } catch (Exception e) { Debug.LogError("[Garage154] THREW " + e); }
            GarageRoom.Forget(); GarageRoom.On = true; LifePc148.Play("raised");
        }

        internal static void SavePicture(RenderTexture rt, string name)
        {
            var was = RenderTexture.active; RenderTexture.active = rt;
            var t = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            t.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); t.Apply(false); RenderTexture.active = was;
            File.WriteAllBytes(Path.Combine(Out, name + ".png"), t.EncodeToPNG()); UnityEngine.Object.DestroyImmediate(t);
        }

        static CarSpec First(string shell) => CarCatalog.All.FirstOrDefault(s => CarModelLibrary.KeyFor(s) == shell);

        static void RaisedPages()
        {
            var one = new[] { Sizes[0] };
            LifeSimManager.UseScratchSave("garage153"); GarageRoom.Forget();
            int cut = LifeHomePreview.clipCount; var px = new StringBuilder();
            try
            {
                void Page(string label, string spec, Toolbox.Raise up, bool off, (string, int, int)[] sizes, string tab = "garage")
                {
                    var s = RoomSave(true, 2, spec, EK); var car = s.cars[0];
                    Toolbox.SetRaise(s, car, up); if (off) WheelSets.Store(s, car, CarCatalog.Get(car.specId)); LifeSimManager.Save();
                    LifeHomePreview.Shoot(Out, "raised_" + label, tab, sizes: sizes, probe: (screen, name) =>
                    {
                        var v = (CarViewer)typeof(LifeHomeScreen).GetField("viewer", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(screen);
                        if (v == null || v.StudioTexture == null) return;
                        var h = v.HeldAt; px.AppendLine($"{name}: picture {v.StudioTexture.width} x {v.StudioTexture.height}, up {h.up:0.00}, held at front {h.front:F2} rear {h.rear:F2}");
                    });
                }
                var W = Toolbox.Raise.Ground; var St = Toolbox.Raise.Stands; var L = Toolbox.Raise.Lift;
                foreach (var (name, id) in new[] { ("hd", "nissan_240sx__96"), ("plain", First("bmw_e30")?.id ?? Spyder) })
                {
                    Page(name + "_wheels", id, W, false, one); Page(name + "_stands", id, St, false, name == "hd" ? Sizes : one);
                    Page(name + "_lift", id, L, false, name == "hd" ? Sizes : one); Page(name + "_off", id, St, true, one);
                }
                foreach (var shell in new[] { "landrover", "classic_van", "viper_gts" })
                    if (First(shell) is CarSpec c) { Page(shell + "_lift", c.id, L, false, one); if (shell != "viper_gts") Page(shell + "_stands", c.id, St, false, one); }
                Page("hd_lift_jackpage", "nissan_240sx__96", L, false, one, "garagejack"); Page("hd_lift_tools", "nissan_240sx__96", L, false, one, "toolbox");
                GarageRoom.On = false; Page("old_page", "nissan_240sx__96", W, false, Sizes);
            }
            finally { GarageRoom.On = true; LifeSimManager.DeleteSave(); LifeSimManager.UseCareerSave(); }
            File.WriteAllText(Path.Combine(Out, "raised_sizes.txt"), px.ToString());
            Debug.Log("[Garage154] pages -> " + Out + (LifeHomePreview.clipCount == cut ? ", no label clipped" : ", CLIPPED " + (LifeHomePreview.clipCount - cut)) + "\n" + px);
        }

        /// <summary>Every shell of the list: where its sill is held, beside the plain figure the boxes under a car without wheels go by.</summary>
        static void HeldTable()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var v = new GameObject("Viewer").AddComponent<CarViewer>(); v.width = 390; v.height = 150;
            var sb = new StringBuilder("shell | jacking point front (x, height, z) | rear | up on stands | up on the lift | car's height | the plain figure's x, height, z\n");
            var seen = new HashSet<string>(); int odd = 0; var sw = new System.Diagnostics.Stopwatch();
            foreach (var spec in CarCatalog.All)
            {
                var def = Paint.DefFor(spec); if (def == null || !seen.Add(def.key)) continue;
                v.Show(def, Paint.FactorySkin(spec, def), CarModelLibrary.SpecGeometry.Of(spec));
                var fit = CarModelLibrary.Fit(def, CarModelLibrary.SpecGeometry.Of(spec));
                PSXRacing.OnFoot.CarShell.StandPlace(def, fit, 0, out var at, out _);
                sw.Start(); float st = v.UpOn(Toolbox.Raise.Stands); sw.Stop(); float li = v.UpOn(Toolbox.Raise.Lift); var h = v.HeldAt; v.CarUp = Toolbox.Raise.Ground;
                float floor = def.colliderCenter.y + fit.dy - def.colliderSize.y * 0.5f, top = def.bodyMesh.bounds.max.y + fit.bodyY;
                bool plain = Mathf.Abs(h.front.x - at.x) < 1e-4f || Mathf.Abs(h.rear.x - at.x) < 1e-4f; if (plain) odd++;
                sb.AppendLine($"{def.key} | {h.front:F3} | {h.rear:F3} | {st:0.00} | {li:0.00} | {top:0.00} | {at.x:0.00} {floor:0.00} {at.z:0.00}{(plain ? "  NOT READ OFF THE SHELL" : "")}");
            }
            sb.AppendLine($"{seen.Count} shells, {odd} not read off the shell, {sw.Elapsed.TotalMilliseconds / Mathf.Max(1, seen.Count):0.0} ms each");
            File.WriteAllText(Path.Combine(Out, "raised_held.txt"), sb.ToString());
            Debug.Log("[Garage154] " + sb);
        }
    }
}
