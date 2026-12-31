using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// ONE MOMENT, TWO RULES (round LAMPSTILL-1230). PSX_FLK_PAIRS=3: the race runs on until a racer 30 to 120 m ahead of the lens, on
    /// the screen and with nothing but his pool, would have lost a good part of it by PC150's rule (the ground held for 0.3 s; PSX_FLK_PAIRBELOW: under this share of it); the clock is
    /// stopped there and the picture taken with that rule and with the game's. PSX_FLK_JUMP=1: then the nearest such racer is thrown
    /// upwards and the same is done at the top of his jump.
    /// </summary>
    public partial class FlickerCheckRunner
    {
        /// <summary>The game's own rule on made-up roads: what is left of the pool 10 m ahead at the worst moment, and one-frame steps.</summary>
        static void PoolLampCases()
        {
            string Case(string name, System.Func<float, int, float> lampY, System.Func<float, int, float> groundY)
            {
                var p = CarLights.PoolLamp.None; float worst = 9f, was = -1f; int steps = 0;
                for (int k = 0; k < 240; k++)
                {
                    float t = k / 60f, lamp = lampY(t, k), g = groundY(t, k), dip = Mathf.Sin(1.5f * Mathf.Deg2Rad);
                    p.Measured(lamp - g, t, k == 0 ? 0f : 1f / 60f);
                    var f = new Vector3(0f, -dip, Mathf.Sqrt(1f - dip * dip));
                    float v = PoolOnRoad(new Vector3(0f, lamp, 0f), f, Vector3.right, 10f, lamp - p.h, 0f) / Mathf.Max(0.5f, PoolOnRoad(new Vector3(0f, lamp, 0f), f, Vector3.right, 10f, 0f, 0f));
                    worst = Mathf.Min(worst, v); if (was >= 0f && Mathf.Abs(v - was) > 0.25f) steps++; was = v;
                }
                return "; " + name + " " + worst.ToString("0.00", Inv) + " (" + steps + " steps)";
            }
            float Up(float t, float m) => 0.65f + m * Mathf.Clamp01(1f - (t - 2f) * (t - 2f) / 0.2025f);
            FlickerCheck.Line("THE RULE on made-up roads, least of the pool left:" + Case("flat", (t, k) => 0.65f, (t, k) => 0f) + Case("a jump of 1 m", (t, k) => Up(t, 1f), (t, k) => 0f) + Case("a jump of 2 m", (t, k) => Up(t, 2f), (t, k) => 0f)
                + Case("a kerb", (t, k) => 0.65f, (t, k) => t > 1.5f && t < 1.9f ? 0.15f : 0f) + Case("a gap in the deck for one frame", (t, k) => 0.65f, (t, k) => k == 100 || k == 170 ? -5f : 0f));
        }

        static readonly FieldInfo fGroundAt = typeof(CarLights).GetField("poolGroundAt", AnyField), fFollows = typeof(CarLights).GetField("PoolFollows", BindingFlags.Static | BindingFlags.Public), fOnce = typeof(CarLights).GetField("PoolOnce", BindingFlags.Static | BindingFlags.Public);

        /// <summary>How far two pictures of one standing moment are apart.</summary>
        static string Apart(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return "-";
            int most = 0, over2 = 0; for (int i = 0; i < a.Length; i++) { if ((i & 3) == 3) continue; int d = Mathf.Abs(a[i] - b[i]); if (d > most) most = d; if (d > 2) over2++; }
            return "at most " + most + " levels, " + over2 + " values over 2";
        }

        /// <summary>The same standing moment by both rules: NAME_old.jpg, NAME_new.jpg; and by the new one with STEADY MAP: NAME_steady.jpg,
        /// held against a second picture of the same (what changes by itself).</summary>
        IEnumerator Pair(string name)
        {
            if (!Draw) yield break;   // (without a card: does the hunt find anybody?)
            float scale = Time.timeScale; Time.timeScale = 0f;
            yield return null; yield return null;
            object once0 = fOnce?.GetValue(null); byte[] first = null, again = null;
            for (int arm = 0; arm < (fOnce != null ? 4 : 2); arm++)
            {
                bool now = arm > 0;
                fFollows.SetValue(null, now); fOnce?.SetValue(null, arm == 3);
                if (!now) foreach (var l in CarLights.ProbeAll)
                    if (l != null && heldGround.TryGetValue(System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(l), out var k) && !float.IsNaN(k.old)) { fPoolGround.SetValue(l, k.old); fGroundAt.SetValue(l, PictureClock.time); }
                for (int i = 0; i < 2; i++)
                {
                    bool done = false; lateWork = () => { if (Camera.main != null) Render(Camera.main); done = true; };
                    yield return null; while (!done) yield return null;
                }
                if (arm != 2) SaveJpg(name + (arm == 0 ? "_old" : arm == 1 ? "_new" : "_steady"), 94);
                if (arm == 1) first = (byte[])pix.Clone(); else if (arm == 2) again = (byte[])pix.Clone();
                if (arm == 3) FlickerCheck.Line("STEADY MAP " + name + ": off against on " + Apart(first, pix) + "; off against off again " + Apart(first, again));
            }
            fFollows.SetValue(null, true); fOnce?.SetValue(null, once0);
            Time.timeScale = scale;
            yield return null;
        }

        /// <summary>PSX_FLK_ABBA=250: the time of a whole frame in the running replay by PC150's rule, the game's, the game's, PC150's,
        /// this many frames each, drawn and not read back; then one push on its own (<see cref="Cost"/>).</summary>
        IEnumerator Abba(int frames, RaceReplay rp)
        {
            if (fFollows == null) yield break;
            stage = "the cost"; var med = new float[4]; var p90 = new float[4];
            for (int arm = 0; arm < 4; arm++)
            {
                fFollows.SetValue(null, arm == 1 || arm == 2); rp.Seek(8f, hard: true); rp.ToolPause(false);
                var t = new List<float>(); float was = 0f;
                for (int i = 0; i < frames + 20; i++)
                {
                    bool done = false;
                    lateWork = () => { done = true; var cam = Camera.main; if (cam == null) return; EnsureTargets(cam); var q = new UnityEngine.Rendering.RenderPipeline.StandardRequest { destination = rt }; if (UnityEngine.Rendering.RenderPipeline.SupportsRenderRequest(cam, q)) UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(cam, q); };
                    yield return null; while (!done) yield return null;
                    float now = Time.realtimeSinceStartup; if (i >= 20) t.Add((now - was) * 1000f); was = now;
                }
                t.Sort(); med[arm] = t[t.Count / 2]; p90[arm] = t[t.Count * 9 / 10];
            }
            fFollows.SetValue(null, true);
            string S(float[] a) => a[0].ToString("0.00", Inv) + " / " + a[1].ToString("0.00", Inv) + " / " + a[2].ToString("0.00", Inv) + " / " + a[3].ToString("0.00", Inv);
            FlickerCheck.Line("FRAME TIME old, new, new, old rule, " + frames + " frames each of the same stretch of the replay: median " + S(med) + " ms, 90 % under " + S(p90) + " ms; " + CarLights.PoolLamps + " pool lamps");
            Cost();
        }

        IEnumerator Pairs(int wanted, bool jump, RaceManager rm, CarController player, RaceReplay rp = null, string prefix = "pair")
        {
            if (fFollows == null) { FlickerCheck.Line("PAIRS: this code has no cure in it"); yield break; }
            stage = "pairs"; float t0 = Time.time, last = -9f; int got = 0;
            CarLights Best(out float old, out float now, out float far, bool any)
            {
                CarLights best = null; old = now = far = 0f; float worst = any ? 9f : EnvF("PSX_FLK_PAIRBELOW", 0.76f); var cam = Camera.main; if (cam == null) return null;
                foreach (var l in CarLights.ProbeAll)
                {
                    if (l == null || !l.isActiveAndEnabled) continue;
                    var cc = l.car != null ? l.car : l.GetComponent<CarController>(); if (cc == null || cc == player || !rm.allCars.Contains(cc)) continue;
                    var pr = l.ProbeNow(); float d = Vector3.Distance(l.transform.position, cam.transform.position); if (d < 30f || d > 120f || !pr.lit || pr.tableW > 0.5f) continue;
                    if (!OnScreen(cam.WorldToViewportPoint(l.transform.position + Vector3.up))) continue;
                    if (!heldGround.TryGetValue(System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(l), out var k) || float.IsNaN(k.old)) continue;
                    var b = fBeams.GetValue(l) as Component[]; if (b == null || b[0] == null) continue; var lamp = b[0].transform;
                    if (!Physics.Raycast(lamp.position + Vector3.up * 0.2f, Vector3.down, out var h, 6f, ~(1 << 2), QueryTriggerInteraction.Ignore)) continue;
                    var fh = new Vector3(lamp.forward.x, 0f, lamp.forward.z).normalized; float road = Physics.Raycast(lamp.position + fh * 10f + Vector3.up * 2.5f, Vector3.down, out var rh, 9f, ~(1 << 2), QueryTriggerInteraction.Ignore) ? rh.point.y : h.point.y;
                    float t = PoolOnRoad(lamp.position, lamp.forward, lamp.right, 10f, h.point.y, road); if (t < 0.4f) continue;
                    float o = PoolOnRoad(lamp.position, lamp.forward, lamp.right, 10f, k.old, road) / t, n = PoolOnRoad(lamp.position, lamp.forward, lamp.right, 10f, lamp.position.y - k.lamp.h, road) / t;
                    if (any ? d < worst * 40f && (best == null || d < far) : o < worst) { best = l; old = o; now = n; far = d; if (!any) worst = o; }
                }
                return best;
            }
            // (PSX_FLK_JUMP=2: before the pairs, while the field is still together)
            bool first = Env("PSX_FLK_JUMP", "0") == "2"; if (jump && first && rp == null) yield return Jump();
            IEnumerator Jump()
            {
                stage = "a jump"; CarLights who = null; float o = 0f, n = 0f, d = 0f, t1 = Time.time;
                while (who == null && Time.time - t1 < 60f) { bool done = false; lateWork = () => { if (Camera.main != null) GroundLog("hunt", Camera.main.transform.position, rm, player); who = Best(out o, out n, out d, true); done = true; }; yield return null; while (!done) yield return null; }
                if (who == null) { FlickerCheck.Line("JUMP: nobody 30 to 120 m ahead on the screen"); yield break; }
                var cc = who.car != null ? who.car : who.GetComponent<CarController>(); var rb = cc.Body; float y0 = rb.position.y;
                rb.linearVelocity += Vector3.up * 5.5f; t1 = Time.time; bool top = false;
                while (!top && Time.time - t1 < 2f) { bool done = false; lateWork = () => { if (Camera.main != null) GroundLog("hunt", Camera.main.transform.position, rm, player); done = true; }; yield return null; while (!done) yield return null; top = Time.time - t1 > 0.15f && rb.linearVelocity.y <= 0.3f; }
                var k = heldGround[System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(who)];
                FlickerCheck.Line("JUMP: place " + rm.GetPosition(cc) + ", " + Vector3.Distance(cc.transform.position, Camera.main.transform.position).ToString("0", Inv) + " m from the lens, " + (rb.position.y - y0).ToString("0.00", Inv) + " m up after " + (Time.time - t1).ToString("0.00", Inv) + " s, lamps held to be " + k.lamp.h.ToString("0.00", Inv) + " m over the road");
                yield return Pair("jump");
            }
            t0 = Time.time;
            bool On() => rp != null ? rp.ReplayTime < Mathf.Min(rp.Duration - 0.5f, 45f) : rm.State != RaceManager.RaceState.Finished;
            while (got < wanted && Time.time - t0 < 90f && On())
            {
                CarLights hit = null; float o = 0f, n = 0f, d = 0f; bool done = false;
                lateWork = () => { if (Camera.main != null) GroundLog("hunt", Camera.main.transform.position, rm, player); if (Time.time - last > 3f) hit = Best(out o, out n, out d, false); done = true; };
                yield return null; while (!done) yield return null;
                if (hit == null) continue;
                last = Time.time; got++;
                var cc = hit.car != null ? hit.car : hit.GetComponent<CarController>();
                if (rp != null) { rp.ToolPause(true); d = Vector3.Distance(hit.transform.position, Camera.main.transform.position); }
                FlickerCheck.Line((rp != null ? "PAIR IN THE REPLAY at tape " + rp.ReplayTime.ToString("0.00", Inv) + " s, " : "PAIR ") + got + ": place " + rm.GetPosition(cc) + ", " + d.ToString("0", Inv) + " m from the lens, " + cc.speedKmh.ToString("0", Inv) + " km/h: his pool 10 m ahead has " + (o * 100f).ToString("0", Inv) + " % of its light by the held ground, " + (n * 100f).ToString("0", Inv) + " % by the game's rule");
                yield return Pair(prefix + got);
                if (rp != null) rp.ToolPause(false);
            }
            if (got < wanted) FlickerCheck.Line("PAIRS: " + got + " of " + wanted + " in " + (Time.time - t0).ToString("0") + " s");
            if (jump && !first && rp == null && rm.State != RaceManager.RaceState.Finished) yield return Jump();
        }
    }
}
