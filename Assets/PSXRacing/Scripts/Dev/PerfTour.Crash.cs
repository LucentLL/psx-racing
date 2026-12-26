using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using PSXRacing.LifeSim;

namespace PSXRacing
{
    /// <summary>
    /// A REAL BLOW IN THE FINISHED GAME, THEN THE TOW, THEN THE GARAGE (REVIEW 12-25, for DAMAGE's bent bodies).
    ///
    ///   -perftour "home=crash,garage&amp;offscreen=3832x2054&amp;still=wall:45:0:0;eye:3:1.6:6:0.6;shot:nose"     PSX_TOUR_CAR=dodge_viper_gts__99
    ///
    /// crash     the career's own car in the street as DRIVE opens it (so what happens to it is banked), then the words of
    ///           still= (PerfTour.Still.cs), then the tow home. A page after it (garage) shows what came home.
    /// wall:MPH:YAW:OFF   a concrete block 0.6 m thick, 7 m wide, 4 m in front of the nose, turned by YAW degrees and OFF m to the
    ///           right; the car goes into it at MPH from where it stood at the first of these words, then two seconds on the brakes; wall:0 takes the block away
    /// loose:MPH:YAW:OFF:KG   the same into a loose block of a car's size (1.75 x 1.3 x 4.4 m, its nose the car's way at YAW 0, its near end 6.3 m
    ///           from the car's middle): a car that stands there and gives way. Both words say how each hit stands to the race-end rule, the old one
    ///           and the new (LAB "realstop"), whichever is on: they part where the car closes fast on what gives way (17 m/s closing, less lost)
    /// ask:1     the reset control (R): on a car that is out the pause menu opens on its tow row
    /// menu:NAME a picture with every overlay canvas in it, which a hidden run draws nowhere else, and the menu's rows as text
    /// &amp;visual=1  SETTINGS > DAMAGE on VISUAL ONLY before the drive begins (0 = FULL; without it the career's own), in the tour's own career
    ///
    ///   the tow:         "home=crash&amp;offscreen=1920x1080&amp;still=pause:1;menu:whole;pause:0;wall:60:0:0;shot:notice;ask:1;menu:tow;pause:0"
    ///   the look alone:  "home=crash,garage&amp;visual=1&amp;offscreen=1920x1080&amp;still=wall:60:0:0;eye:3:1.6:6:0.6;shot:nose;eye:0;ask:1;menu:none"
    /// </summary>
    public partial class PerfTour
    {
        GameObject wallBlock;
        bool wallHome; Vector3 wallAt; Quaternion wallTurn;

        IEnumerator HomeCrash(int hour, int weather)
        {
            string only = ShotLink.Query(Request() ?? "", "visual");
            if (!string.IsNullOrEmpty(only) && VisualOnly.In(S) != (only == "1")) VisualOnly.Toggle();   // (before the drive: it is read as the drive arms its book)
            yield return HomeDrive(hour, weather, false);
            if (car == null || Camera.main == null) { Say("FAIL home crash: no car in the street"); yield break; }
            Say("CRASH damage in the settings: " + VisualOnly.Label + "; this drive: " + (VisualOnly.Drives(car.GetComponent<CollisionResponder>()) ? "VISUAL ONLY" : "FULL"));
            int w = 1920, h = 1080;
            var wh = (offscreenArg ?? "").ToLowerInvariant().Split('x');
            if (wh.Length == 2 && int.TryParse(wh[0], out int ow) && int.TryParse(wh[1], out int oh) && ow >= 16 && oh >= 16) { w = ow; h = oh; }
            var rt = new RenderTexture(w, h, 32, RenderTextureFormat.Default) { antiAliasing = 1, name = "PerfTourCrash" };
            rt.Create();
            var holder = new GameObject("PerfTourCrash"); holder.SetActive(false);
            var off = holder.AddComponent<OffscreenView>(); off.cam = Camera.main; off.rt = rt; off.mirrors = true;
            holder.SetActive(true);
            // (a hurt driver would end the drive in the middle of the pictures: noted, and the tow comes at the end as it is)
            var was = InjuryFx.EndDriveOverride;
            InjuryFx.EndDriveOverride = o => Say("CRASH the driver is hurt (" + o + "): the drive would end here");
            wallHome = false;
            yield return StillCheck("crash", off);
            InjuryFx.EndDriveOverride = was;
            if (wallBlock != null) Destroy(wallBlock);
            string owned = RaceHandoff.CarId; int fee = S.money;
            Say("CRASH the tow is called: car " + owned + ", needs it " + CareerDrive.NeedsTow(car));
            Destroy(holder);
            PauseMenu.EndDriveForInjury(car);
            for (float t0 = Time.realtimeSinceStartup; Time.realtimeSinceStartup - t0 < 60f && SceneManager.GetActiveScene().buildIndex != 0;) yield return null;
            for (float t0 = Time.realtimeSinceStartup; Time.realtimeSinceStartup - t0 < 4f;) yield return null;
            rt.Release();
            var mine = S.FindCar(owned);
            Say("CRASH home again: scene " + SceneManager.GetActiveScene().name + ", money " + fee + " to " + S.money + ", faults on the car " + (mine == null ? "NO SUCH CAR" : mine.faults.Count.ToString()));
        }

        /// <summary>menu:NAME - the view as it is with the overlay canvases over it (DeskShot), and what the pause menu says.</summary>
        IEnumerator StillMenu(string name, OffscreenView off)
        {
            yield return null; yield return null;
            var was = (deskW, deskH, deskRt, deskUi, deskView, pics: deskPics.Count);
            deskW = off.rt.width; deskH = off.rt.height; deskRt = off.rt; deskView = off;
            deskUi = new RenderTexture(deskW, deskH, 32, RenderTextureFormat.Default) { antiAliasing = 1, name = "PerfTourMenu" };
            deskUi.Create();
            try { StillPng(name, DeskShot(name), deskW, deskH, false); }
            catch (System.Exception e) { StillSay("MENU " + name + ": NO PICTURE, " + e.GetType().Name + " " + e.Message); }
            if (deskPics.Count > was.pics) deskPics.RemoveRange(was.pics, deskPics.Count - was.pics);
            deskUi.Release(); Destroy(deskUi);
            (deskW, deskH, deskRt, deskUi, deskView, _) = was;
            var pm = FindFirstObjectByType<PauseMenu>(FindObjectsInactive.Include);
            string rows = "";
            if (pm != null && PauseMenu.IsOpen)
                foreach (var t in pm.GetComponentsInChildren<UnityEngine.UI.Text>())
                    if (t.isActiveAndEnabled && !string.IsNullOrWhiteSpace(t.text)) rows += (rows.Length > 0 ? " | " : "") + t.text.Replace("\n", "/");
            var es = UnityEngine.EventSystems.EventSystem.current;
            var on = es != null && es.currentSelectedGameObject != null ? es.currentSelectedGameObject.GetComponentInChildren<UnityEngine.UI.Text>() : null;
            StillSay("MENU " + name + ": " + (PauseMenu.IsOpen ? "open" : "shut") + ", the car is out: " + CarOut.Is(car) + ", needs the tow: " + (car != null && CareerDrive.NeedsTow(car)) +
                     ", this drive: " + (car != null && VisualOnly.Drives(car.GetComponent<CollisionResponder>()) ? "VISUAL ONLY" : "FULL") + ", the cursor on: " + (on != null ? on.text : "nothing") + "; it reads: " + rows);
        }

        IEnumerator StillWall(float mph, float yaw, float aside, float kg = 0f)
        {
            if (!wallHome) { wallHome = true; wallAt = car.transform.position; wallTurn = car.transform.rotation; }
            if (wallBlock != null) Destroy(wallBlock);
            if (mph <= 0f) { yield return null; yield return null; yield break; }   // (wall:0 - the block away, for a free look at the car)
            var ai = car.GetComponent<AIDriver>(); if (ai != null) Destroy(ai);
            car.TeleportTo(wallAt + Vector3.up * 0.05f, wallTurn);
            for (float t0 = Time.time; Time.time - t0 < 1.5f;) { car.throttleInput = 0f; car.brakeInput = 1f; car.steerInput = 0f; yield return null; }
            var f = car.transform.forward; f.y = 0f; f.Normalize();
            Vector3 at = car.transform.position + f * (kg > 0f ? 8.5f : 6.6f) + Vector3.Cross(Vector3.up, f) * aside;
            if (Physics.Raycast(at + Vector3.up * 3f, Vector3.down, out var hit, 12f, ~((1 << 2) | (1 << 10)), QueryTriggerInteraction.Ignore)) at = hit.point;
            wallBlock = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wallBlock.name = "Block";
            wallBlock.transform.SetPositionAndRotation(at + Vector3.up * 0.5f, Quaternion.LookRotation(Quaternion.Euler(0f, yaw, 0f) * f, Vector3.up));
            wallBlock.transform.localScale = new Vector3(7f, 1f, 0.6f);
            if (kg > 0f)
            {
                wallBlock.name = "LooseCar";
                wallBlock.transform.position = at + Vector3.up * 0.75f;
                wallBlock.transform.localScale = new Vector3(1.75f, 1.3f, 4.4f);
                var loose = wallBlock.AddComponent<Rigidbody>();
                loose.mass = kg; loose.collisionDetectionMode = CarController.TrafficSweep;   // (as traffic is; CarOutPlayCheck's table has the same block)
            }
            foreach (var m in Resources.FindObjectsOfTypeAll<Material>())
                if (m != null && m.name.ToLowerInvariant().Contains("concrete")) { wallBlock.GetComponent<MeshRenderer>().sharedMaterial = m; break; }
            var body = car.GetComponent<Rigidbody>();
            var cr = car.GetComponent<CollisionResponder>(); var hits = cr != null ? cr.Hits : null;
            float v = mph * 0.44704f, met = -1f, lost = 0f; var step = new WaitForFixedUpdate();
            for (float t0 = Time.time; Time.time - t0 < 1.2f;)
            {
                car.brakeInput = 0f; car.throttleInput = 0f; car.handbrakeInput = false;
                body.linearVelocity = f * v;
                yield return step;
                float now = Vector3.Dot(body.linearVelocity, f);
                // (the first touch ends the push. By the speed left alone, a graze that takes less than a fifth of it was pushed on into the wall step after step)
                if (now < v * 0.8f || (hits != null && hits.LostNow > 0.2f)) { met = now; break; }
            }
            for (float t0 = Time.time; Time.time - t0 < 2.5f;) { car.throttleInput = 0f; car.brakeInput = 1f; if (hits != null) lost = Mathf.Max(lost, hits.LostNow); yield return null; }
            var led = cr != null ? cr.Damage : null;
            string s = (kg > 0f ? "LOOSE " + kg.ToString("0", SCI) + " kg, " : "WALL ") + mph.ToString("0", SCI) + " mph, turned " + yaw.ToString("0", SCI) + ", " + aside.ToString("0.0", SCI) + " aside: " + (met < 0f ? "NEVER MET" : "met, " + met.ToString("0.0", SCI) + " m/s left after the step");
            if (led == null) s += "; no damage book on this car";
            else foreach (var i in led.incidents)
                s += "; zone " + i.zone + " side " + i.side + " corner " + i.corner + " dv " + i.dv.ToString("0.0", SCI) + " band " + i.band + " dents " + (i.dents == null ? 0 : i.dents.Count);
            StillSay(s);
            if (led != null)
            {
                bool on = DamageRules.RealStopOn; string old = "", now = "";
                foreach (var i in led.incidents)
                {
                    DamageRules.RealStopOn = false; old += (old.Length > 0 ? ", " : "") + DamageRules.FailName(DamageRules.FailOf(i));
                    DamageRules.RealStopOn = true; now += (now.Length > 0 ? ", " : "") + DamageRules.FailName(DamageRules.FailOf(i));
                    StillSay("  hit on zone " + i.zone + ": closing " + i.closing.ToString("0.0", SCI) + ", delta-V " + i.dv.ToString("0.0", SCI) + ", really lost " + DamageRules.Lost(i).ToString("0.0", SCI) + " m/s; a race ends at " + DamageRules.FailMps.ToString("0", SCI));
                }
                DamageRules.RealStopOn = on;
                StillSay("  RACE-END RULE: the old one says " + (old.Length > 0 ? old : "no hit") + "; the new one says " + (now.Length > 0 ? now : "no hit") + "; on is the " + (on ? "new" : "old") + " one; most lost " + lost.ToString("0.0", SCI) + " m/s; the car is out: " + CarOut.Is(car));
            }
            foreach (var mf in car.GetComponentsInChildren<MeshFilter>())
                if (mf.GetComponent<CrashBody>() != null) StillSay("  body " + mf.name + ": " + CrashBody.Tell(mf));
            StillSay("  the car at " + car.transform.position.ToString("0.0", SCI) + ", " + Vector3.Angle(car.transform.up, Vector3.up).ToString("0", SCI) + " deg off level, engine power x " + car.faultAccelMult.ToString("0.00", SCI));
        }
    }
}
