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
    /// </summary>
    public partial class PerfTour
    {
        GameObject wallBlock;
        bool wallHome; Vector3 wallAt; Quaternion wallTurn;

        IEnumerator HomeCrash(int hour, int weather)
        {
            yield return HomeDrive(hour, weather, false);
            if (car == null || Camera.main == null) { Say("FAIL home crash: no car in the street"); yield break; }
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

        IEnumerator StillWall(float mph, float yaw, float aside)
        {
            if (!wallHome) { wallHome = true; wallAt = car.transform.position; wallTurn = car.transform.rotation; }
            if (wallBlock != null) Destroy(wallBlock);
            if (mph <= 0f) { yield return null; yield return null; yield break; }   // (wall:0 - the block away, for a free look at the car)
            var ai = car.GetComponent<AIDriver>(); if (ai != null) Destroy(ai);
            car.TeleportTo(wallAt + Vector3.up * 0.05f, wallTurn);
            for (float t0 = Time.time; Time.time - t0 < 1.5f;) { car.throttleInput = 0f; car.brakeInput = 1f; car.steerInput = 0f; yield return null; }
            var f = car.transform.forward; f.y = 0f; f.Normalize();
            Vector3 at = car.transform.position + f * 6.6f + Vector3.Cross(Vector3.up, f) * aside;
            if (Physics.Raycast(at + Vector3.up * 3f, Vector3.down, out var hit, 12f, ~((1 << 2) | (1 << 10)), QueryTriggerInteraction.Ignore)) at = hit.point;
            wallBlock = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wallBlock.name = "Block";
            wallBlock.transform.SetPositionAndRotation(at + Vector3.up * 0.5f, Quaternion.LookRotation(Quaternion.Euler(0f, yaw, 0f) * f, Vector3.up));
            wallBlock.transform.localScale = new Vector3(7f, 1f, 0.6f);
            foreach (var m in Resources.FindObjectsOfTypeAll<Material>())
                if (m != null && m.name.ToLowerInvariant().Contains("concrete")) { wallBlock.GetComponent<MeshRenderer>().sharedMaterial = m; break; }
            var body = car.GetComponent<Rigidbody>();
            float v = mph * 0.44704f, met = -1f; var step = new WaitForFixedUpdate();
            for (float t0 = Time.time; Time.time - t0 < 1.2f;)
            {
                car.brakeInput = 0f; car.throttleInput = 0f; car.handbrakeInput = false;
                body.linearVelocity = f * v;
                yield return step;
                float now = Vector3.Dot(body.linearVelocity, f);
                if (now < v * 0.8f) { met = now; break; }
            }
            for (float t0 = Time.time; Time.time - t0 < 2.5f;) { car.throttleInput = 0f; car.brakeInput = 1f; yield return null; }
            var cr = car.GetComponent<CollisionResponder>(); var led = cr != null ? cr.Damage : null;
            string s = "WALL " + mph.ToString("0", SCI) + " mph, turned " + yaw.ToString("0", SCI) + ", " + aside.ToString("0.0", SCI) + " aside: " + (met < 0f ? "NEVER MET" : "met, " + met.ToString("0.0", SCI) + " m/s left after the step");
            if (led == null) s += "; no damage book on this car";
            else foreach (var i in led.incidents)
                s += "; zone " + i.zone + " side " + i.side + " corner " + i.corner + " dv " + i.dv.ToString("0.0", SCI) + " band " + i.band + " dents " + (i.dents == null ? 0 : i.dents.Count);
            StillSay(s);
            foreach (var mf in car.GetComponentsInChildren<MeshFilter>())
                if (mf.GetComponent<CrashBody>() != null) StillSay("  body " + mf.name + ": " + CrashBody.Tell(mf));
            StillSay("  the car at " + car.transform.position.ToString("0.0", SCI) + ", " + Vector3.Angle(car.transform.up, Vector3.up).ToString("0", SCI) + " deg off level, engine power x " + car.faultAccelMult.ToString("0.00", SCI));
        }
    }
}
