using System;
using System.Collections;
using System.Globalization;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;
using PSXRacing.LifeSim;
using PSXRacing.OnFoot;
using PSXRacing.Town;

namespace PSXRacing
{
    /// <summary>
    /// OPEN PARTS AND THE LIFT, in the finished game (PC147, 12-28). Test words only; the game itself calls none of it.
    ///
    /// home=garage&amp;parts=Hood@150,DoorL.DoorR@110,Glass@-25,None   the car's page: exactly these parts open (None = all shut), asked for as the
    ///                    OPEN button asks (CarParts.Request); a picture at that angle, or at the angles of yaws=
    /// home=foot          on foot at home, his car in the garage, the lift bought; then the words of still=, with these three more:
    /// still= parts:Hood.DoorL   exactly these parts of the shown car open (Hood, DoorL, DoorR, Doors, Glass, All, None); any place with a car
    ///           both say what was granted, which engine stands there and THE LONGEST FRAME of the opening beside the longest one before it
    /// still= lift:up / lift:down   the garage's own lift, at its own speed, until it stands
    /// still= under:front|under|rear|middle|tank   the eye of a man under the lifted car (eye:0 lets go)
    /// </summary>
    public partial class PerfTour
    {
        static int PartsMask(string names)
        {
            int m = 0;
            foreach (var n in names.Split('.', ' ', '+'))
                switch (n.Trim().ToLowerInvariant())
                {
                    case "hood": m |= CarParts.Hood; break;
                    case "glass": case "hatch": case "trunk": m |= CarParts.Trunk; break;
                    case "doorl": m |= CarParts.DoorL; break;
                    case "doorr": m |= CarParts.DoorR; break;
                    case "doors": m |= CarParts.Doors; break;
                    case "all": m |= CarParts.All; break;
                }
            return m;
        }

        IEnumerator PartsTo(MeshFilter body, CarModelDef def, string names, Action<string> say)
        {
            if (body == null || def == null) { say("PARTS " + names + ": FAIL, no car is shown"); yield break; }
            float before = 0f, worst = 0f, t0; int at = 0, n = 0, was = CarParts.MaskOf(body);
            for (int i = 0; i < 45; i++) { yield return null; if (i > 4) before = Mathf.Max(before, Time.unscaledDeltaTime); }
            int want = PartsMask(names) & CarParts.Available(def), loads = CarEngineBay.EngineAssets.Loads;
            bool got = CarParts.Request(body, def, want, player: true);
            for (t0 = Time.realtimeSinceStartup; Time.realtimeSinceStartup - t0 < 2.5f;)
            {
                yield return null; n++;
                if (Time.unscaledDeltaTime > worst) { worst = Time.unscaledDeltaTime; at = n; }
            }
            var bay = CarEngineBay.Of(body);
            say($"PARTS {names} on {def.key}: {(got && CarParts.MaskOf(body) == want ? "OK" : "FAIL")}, granted {got}, open {was} to {CarParts.MaskOf(body)} of {CarParts.Available(def)}; " +
                $"longest frame {(worst * 1000f).ToString("0.0", SCI)} ms (frame {at} of {n}), before it {(before * 1000f).ToString("0.0", SCI)} ms; " +
                $"engine {(bay == null ? "none" : (bay.Shown ? "shown" : "not shown") + ", " + bay.EngineAsset + " in " + bay.KitAsset)}, real engines {EngineReal.Active}, loaded now {CarEngineBay.EngineAssets.Loads - loads}, longest wait {CarEngineBay.LongestWait.ToString("0.00", SCI)} s");
        }

        IEnumerator PartsPage(string id, CarViewer v)
        {
            foreach (var step in (ShotLink.Query(Request() ?? "", "parts") ?? "").Split(','))
            {
                if (step.Trim().Length == 0) continue;
                var q = step.Split('@');
                yield return PartsTo(v.BodyRenderer != null ? v.BodyRenderer.GetComponent<MeshFilter>() : null, v.Shown, q[0], Say);
                string name = id + "_" + q[0].Trim().Replace(' ', '.');
                if (q.Length < 2 || !float.TryParse(q[1], NumberStyles.Float, SCI, out float want)) { yield return LookYaws(name, v); continue; }
                for (int i = 0; i < 6 && Mathf.Abs(Mathf.DeltaAngle(v.Yaw, want)) > 0.5f; i++) { v.TurnBy(Mathf.DeltaAngle(v.Yaw, want)); yield return null; yield return null; }
                for (int i = 0; i < 30; i++) yield return null;
                yield return new WaitForEndOfFrame();
                var rt = v.Studio && v.StudioTexture != null ? v.StudioTexture : v.Picture;
                StillPng(name + "_yaw" + q[1], StillRead(rt), rt.width, rt.height, false);
            }
        }

        IEnumerator HomeFoot(int hour, int weather)
        {
            // (the tour's own career: the money and the lift are not his)
            S.money = Mathf.Max(S.money, 100000); S.garageSlots = Mathf.Max(S.garageSlots, 2);
            Say("FOOT the lift: " + (Toolbox.Buy(S, Toolbox.Lift) ?? "bought"));
            RaceHandoff.ClearAll(); TownReturn.Clear();
            LifeHomeScreen.PendingTab = "garagewalk";   // (MY CARS' own way into the house)
            LifeSimManager.Save();
            SceneManager.LoadScene(0);
            car = null; GarageWorld g = null;
            for (float t0 = Time.realtimeSinceStartup; Time.realtimeSinceStartup - t0 < 240f;)
            {
                yield return null;
                if (RaceHandoff.FreeRoam && SceneManager.GetActiveScene().buildIndex != TownLayout.HomeSceneIndex)   // (as HomeDrive)
                {
                    if (hour >= 0) RaceHandoff.TimeOfDayIndex = hour;
                    if (weather >= 0) RaceHandoff.WeatherOverride = weather;
                }
                if (SceneManager.GetActiveScene().buildIndex != TownLayout.HomeSceneIndex || !ForecourtMode.OnFoot || !HomeArrival.Settled || Camera.main == null) continue;
                g = FindFirstObjectByType<GarageWorld>();
                if (g != null && g.liveCar != null) { car = g.liveCar; break; }
            }
            if (car == null) { Say("FAIL home foot: not on foot at home with a car (scene " + SceneManager.GetActiveScene().name + ", garage " + (g != null) + ")"); yield break; }
            int w = 1920, h = 1080;
            var wh = (offscreenArg ?? "").ToLowerInvariant().Split('x');
            if (wh.Length == 2 && int.TryParse(wh[0], out int ow) && int.TryParse(wh[1], out int oh) && ow >= 16 && oh >= 16) { w = ow; h = oh; }
            var rt = new RenderTexture(w, h, 32, RenderTextureFormat.Default) { antiAliasing = 1, name = "PerfTourFoot" };
            rt.Create();
            var holder = new GameObject("PerfTourFoot"); holder.SetActive(false);
            var off = holder.AddComponent<OffscreenView>(); off.cam = Camera.main; off.rt = rt; off.mirrors = false;
            holder.SetActive(true);
            for (float t0 = Time.realtimeSinceStartup; Time.realtimeSinceStartup - t0 < 4f;) yield return null;
            Say("FOOT in the garage: " + car.GetComponent<CarBody>().Def.key + " at " + car.transform.position.ToString("0.0") + ", bay at " + g.bays[0].position.ToString("0.0"));
            yield return StillCheck("foot", off);
            if (stillEye != null) { Destroy(stillEye); stillEye = null; }
            Destroy(holder);
            yield return null;
            rt.Release();
        }

        IEnumerator PartsLift(bool up)
        {
            const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            var g = FindFirstObjectByType<GarageWorld>(); object live = null;
            if (g != null && typeof(GarageWorld).GetField("bayStates", Any)?.GetValue(g) is IEnumerable all)
                foreach (var s in all) if ((bool)s.GetType().GetField("live", Any).GetValue(s)) live = s;
            var raise = typeof(GarageWorld).GetMethod("SetRaise", Any);
            if (live == null || raise == null || car == null) { StillSay("LIFT: FAIL, no garage here with the car in its bay"); yield break; }
            float Of(string f) => (float)live.GetType().GetField(f, Any).GetValue(live);
            var gear = car.GetComponent<InspectionGear>(); float t0 = Time.realtimeSinceStartup, worst = 0f; int still = 0;
            raise.Invoke(g, new object[] { live, up ? Toolbox.Raise.Lift : Toolbox.Raise.Ground, false });
            while (Time.realtimeSinceStartup - t0 < 60f && still < 30)
            {
                yield return null; worst = Mathf.Max(worst, Time.unscaledDeltaTime);
                bool there = Mathf.Abs(Of("height") - Of("target")) < 0.001f && (!up || !InspectionGear.On || gear == null || !InspectionGear.SupportsInspection(car.GetComponent<CarBody>().Def) || gear.Inspecting);
                still = there ? still + 1 : 0;
            }
            StillSay($"LIFT {(up ? "up" : "down")}: {(still >= 30 && (Of("height") > 0.5f) == up ? "OK" : "FAIL")}, {Of("height").ToString("0.00", SCI)} m, {(Time.realtimeSinceStartup - t0).ToString("0.0", SCI)} s, longest frame {(worst * 1000f).ToString("0.0", SCI)} ms, " +
                     $"row undercar {(InspectionGear.On ? "on" : "off")}, its parts {(gear != null && gear.Inspecting ? "shown" : "not shown")}");
        }

        void PartsUnder(OffscreenView off, string where)
        {
            var g = FindFirstObjectByType<GarageWorld>();
            if (g == null || g.bays == null || g.bays.Length == 0) { StillSay("UNDER: FAIL, no garage here"); return; }
            Vector3 m = g.bays[0].position, f = g.bays[0].forward, r = g.bays[0].right, eye, at;   // (the places of Editor/GearShots.cs)
            switch (where)
            {
                case "front": eye = f * 2.9f + r * 0.35f + Vector3.up * 1.55f; at = f * 0.7f + Vector3.up * 2f; break;
                case "rear": eye = f * -2.6f - r * 0.5f + Vector3.up * 1.45f; at = f * -0.6f + Vector3.up * 2.05f; break;
                case "middle": eye = f - r * 0.45f + Vector3.up; at = f * -0.9f + Vector3.up * 2.05f; break;
                case "tank": eye = f * -0.5f + r * 0.1f + Vector3.up * 1.1f; at = f * -1.55f + r * 0.1f + Vector3.up * 2.1f; break;
                default: eye = f * 0.2f + r * 0.15f + Vector3.up * 1.2f; at = f * 1.6f + Vector3.up * 2.1f; break;
            }
            if (stillEye != null) Destroy(stillEye);
            stillEye = new GameObject("StillEye");
            var rig = stillEye.AddComponent<PopRig>(); rig.cam = off.cam;
            rig.pos = m + eye; rig.rot = Quaternion.LookRotation(at - eye, Vector3.up); rig.on = true;
        }
    }
}
