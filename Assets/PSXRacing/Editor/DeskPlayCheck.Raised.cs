using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>garage154, played: the car up in the room and down again with nothing left behind, INSPECT from below while it is up
    /// (PSX_DESKSHOTS_PLAYONLY=raised, Garage153Shots.Raised), and the time a frame of MY CARS takes beside the page as it was (raisedtimes).</summary>
    public partial class DeskPlayRunner
    {
        CarViewer TheViewer => Get<CarViewer>("viewer");

        IEnumerator RaisedPlay()
        {
            hardStop = Time.realtimeSinceStartup + 2400f;
            string clean = JsonUtility.ToJson(S);
            Garage153Shots.RoomSave(true, 2, "nissan_240sx__96", "honda_civic_type_r__ek___97");
            Set("garageShowId", ""); Set("garageCarId", ""); Go("garage"); yield return Settle();
            var car = S.ActiveCar; Rect At() { Eye.GarageSpot("car", out var r, out _); return r; }
            Vector3[] Parts() => new[] { Eye.BodyRenderer.transform.parent.localPosition, Eye.WheelRenderer(0).transform.localPosition, Eye.WheelRenderer(3).transform.localPosition };
            var low = At(); var was = Parts();
            Ok(Eye.HeldAt.up == 0f, "on its wheels: it stands on the floor");
            foreach (var (to, least) in new[] { (Toolbox.Raise.Lift, 0.8f), (Toolbox.Raise.Stands, 0.1f) })
            {
                Toolbox.SetRaise(S, car, to); Go("garage"); yield return Settle();
                var h = Eye.HeldAt; var at = At();
                Ok(h.up > least && at.yMin > low.yMin && at.yMax <= 1f, to + ": it is up, its frame with it, inside the picture", $"{h.up:0.00} m, {low.yMin:0.00}..{low.yMax:0.00} -> {at.yMin:0.00}..{at.yMax:0.00}");
                Ok(Parts().SequenceEqual(was), "between two frames car and wheels are where they were");
                Ok(Find("Btn_garage_stands") == null == (to == Toolbox.Raise.Stands) && Find("Btn_garage_jack") != null, "the stands are " + (to == Toolbox.Raise.Stands ? "under it, not in the corner" : "in the corner"));
                EveryButton("the room, car " + to);
            }
            Toolbox.SetRaise(S, car, Toolbox.Raise.Ground); Go("garage"); yield return Settle();
            Ok(Eye.HeldAt.up == 0f && Find("Btn_garage_stands") != null && At() == low && GameObject.Find("HeldUp") == null, "down again: as before");

            DeskShots.Say("-- INSPECT from below");
            bool ease = CarViewer.InspectEase, draw = BenchPicture.Drawing; CarViewer.InspectEase = false; BenchPicture.Drawing = false;
            Inspection.Enter(S, car);
            foreach (var (up, comp, part) in new[] { (Toolbox.Raise.Ground, Inspection.Comp.Body, "exhaust"), (Toolbox.Raise.Stands, Inspection.Comp.Body, "exhaust"), (Toolbox.Raise.Lift, Inspection.Comp.Body, "exhaust"),
                (Toolbox.Raise.Stands, Inspection.Comp.Steering, "tierods"), (Toolbox.Raise.Lift, Inspection.Comp.Suspension, "springs"), (Toolbox.Raise.Lift, Inspection.Comp.Suspension, "controlarms"),
                (Toolbox.Raise.Stands, Inspection.Comp.Driveline, "diff"), (Toolbox.Raise.Lift, Inspection.Comp.Engine, "oilpan"), (Toolbox.Raise.Stands, Inspection.Comp.Driveline, "") })
            {
                Toolbox.SetRaise(S, car, up);
                Set("inspectCarId", car.id); Set("benchCarId", car.id); Set("inspectComp", comp); Set("benchSubKey", part); Go("inspect");
                float end = Time.realtimeSinceStartup + 120f; yield return Frames(6);
                while (Time.realtimeSinceStartup < end && !(TheViewer.LitSettled && Frame0(TheViewer))) yield return null;
                yield return Frames(6);
                var v = TheViewer; var held = GameObject.Find("HeldUp");
                Ok(v.Inspecting == CarViewer.InspectView.Under && (part == "" || v.LitCount > 0), up + ", " + comp + " " + part + ": seen from below", v.Inspecting + ", " + v.LitCount + " lit");
                Ok(held != null == (up != Toolbox.Raise.Ground) && (held == null || held.GetComponentsInChildren<MeshRenderer>().Length == (up == Toolbox.Raise.Lift ? 5 : 8)), "what holds it is in the picture: " + (held == null ? "nothing, it is on its wheels" : string.Join(" ", held.transform.Cast<Transform>().Select(t => t.name))));
                v.RenderNow(); Garage153Shots.SavePicture(v.Target2, "raised_inspect_" + up + "_" + comp + "_" + part);
            }
            Set("inspectComp", Inspection.Comp.Body); Set("benchSubKey", ""); Go("inspect"); yield return Frames(6);
            Ok(GameObject.Find("HeldUp") == null, "the whole car: nothing under it", TheViewer.Inspecting);
            CarViewer.InspectEase = ease; BenchPicture.Drawing = draw;
            JsonUtility.FromJsonOverwrite(clean, S);
        }
        static bool Frame0(CarViewer v) => v.Inspecting != CarViewer.InspectView.Under || v.GetComponentInChildren<InspectionGear>() == null || v.GetComponentInChildren<InspectionGear>().Inspecting;

        /// <summary>The first time the tab opens after the start, with everything still to load: once, so only the room has it.</summary>
        IEnumerator RoomFirst()
        {
            Garage153Shots.RoomSave(true, 2, "nissan_240sx__96", "honda_civic_type_r__ek___97");
            Go("main"); yield return Frames(20); yield return Seconds(2f);
            var clock = System.Diagnostics.Stopwatch.StartNew(); Go("garage"); double build = clock.Elapsed.TotalMilliseconds;
            float top = 0f; int at = 0;
            for (int i = 1; i <= 40; i++) { yield return null; if (Time.unscaledDeltaTime > top) { top = Time.unscaledDeltaTime; at = i; } }
            DeskShots.Say($"the room the first time: opens with {top * 1000f:0.0} ms (frame {at}; building the page {build:0.0})");
        }

        /// <summary>The page as it was and the room, the same car: the longest frame when the tab opens, and a frame at rest.</summary>
        IEnumerator RoomTimes()
        {
            hardStop = Time.realtimeSinceStartup + 1800f;
            Garage153Shots.RoomSave(true, 2, "nissan_240sx__96", "honda_civic_type_r__ek___97");
            DeskShots.Say("-- a frame of MY CARS: the room beside the GARAGE page as it was (LAB row garageroom off), the same save and box, by turns, " + SystemInfo.graphicsDeviceName + ", " + Screen.width + "x" + Screen.height);
            int fps = Application.targetFrameRate, sync = QualitySettings.vSyncCount; Application.targetFrameRate = -1; QualitySettings.vSyncCount = 0;
            var table = new List<string>(); var ft = new FrameTiming[1];
            foreach (string from in new[] { "main", "computer" })
                for (int round = 0; round < 3; round++)
                    foreach (bool room in new[] { false, true })
                    {
                        GarageRoom.On = room; yield return Frames(8); Set("garageShowId", ""); Go(from); yield return Frames(10); yield return Seconds(1.5f);
                        var clock = System.Diagnostics.Stopwatch.StartNew(); Go("garage"); double build = clock.Elapsed.TotalMilliseconds;
                        float top = 0f; int at = 0;
                        for (int i = 1; i <= 40; i++) { yield return null; if (Time.unscaledDeltaTime > top) { top = Time.unscaledDeltaTime; at = i; } }
                        yield return Seconds(4.2f);
                        var dt = new List<float>(); double main = 0, render = 0, gpu = 0; int n = 0;
                        for (int i = 0; i < 60; i++)
                        {
                            yield return null; dt.Add(Time.unscaledDeltaTime * 1000f);
                            FrameTimingManager.CaptureFrameTimings(); if (FrameTimingManager.GetLatestTimings(1, ft) == 0) continue;
                            main += ft[0].cpuMainThreadFrameTime - ft[0].cpuMainThreadPresentWaitTime; render += ft[0].cpuRenderThreadFrameTime; gpu += ft[0].gpuFrameTime; n++;
                        }
                        dt.Sort(); var v = TheViewer; var tex = v != null ? v.StudioTexture : null;
                        // the picture's own share of the main thread: culling it and handing it over, twice with the floor's mirror
                        clock.Restart(); for (int i = 0; i < 10; i++) v.RenderNow(); double draw = clock.Elapsed.TotalMilliseconds / 10;
                        int seen = v != null && v.Room != null ? v.Room.GetComponentsInChildren<Renderer>().Length : 0;
                        string line = $"{(room ? "the room " : "as it was")} from {from}, {round + 1}: opens with {top * 1000f:0.0} ms (frame {at}; building the page {build:0.0}); at rest {dt[30]:0.00} ms, longest {dt[59]:0.0}; main thread {main / Mathf.Max(1, n):0.00}, render thread {render / Mathf.Max(1, n):0.00}, graphics {gpu / Mathf.Max(1, n):0.00}; RenderNow {draw:0.00}; picture {(tex != null ? tex.width + "x" + tex.height : "none")}, {seen} pieces of room";
                        table.Add(line); DeskShots.Say("  " + line);
                        if (room && round == 0 && from == "main")
                            foreach (var up in new[] { Toolbox.Raise.Lift, Toolbox.Raise.Stands })
                            {
                                Toolbox.SetRaise(S, S.ActiveCar, up); clock.Restart(); Go("garage"); double b2 = clock.Elapsed.TotalMilliseconds; yield return Frames(4);
                                clock.Restart(); for (int i = 0; i < 10; i++) v.RenderNow(); DeskShots.Say($"    {up}: building the page {b2:0.0} ms, RenderNow {clock.Elapsed.TotalMilliseconds / 10:0.00}");
                                Toolbox.SetRaise(S, S.ActiveCar, Toolbox.Raise.Ground);
                            }
                    }
            GarageRoom.On = true; Application.targetFrameRate = fps; QualitySettings.vSyncCount = sync;
            File.WriteAllLines(Path.Combine(Garage153Shots.Out, "raised_times.txt"), table);
            yield return Frames(8);
        }
    }
}
