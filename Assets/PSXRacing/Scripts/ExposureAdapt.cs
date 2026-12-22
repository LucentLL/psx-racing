using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// THE EYE'S ADAPTATION (the colour pass, C10, 2026-09-29): _PSXAdapt,
    /// which multiplies the hour's exposure on every lit surface and the sky,
    /// the fog and the emitters with it (Shaders/PSXTone.cginc).
    ///
    /// C2 gave each hour ONE exposure, set for its sunlit road. Under a roof
    /// that is the wrong one: the sky map takes an underpass's ambient to a
    /// fifth (SunShadows' sky map) and the sun is gone, so the Little
    /// Switzerland tunnel sat on the grade's floor at a clear noon (T2: road
    /// 35, walls 31 of 255) and the underside of the Samuel Street deck near
    /// it - black holes where a real eye, or a camera's meter, opens up.
    ///
    /// WHAT IT MEASURES: how OPEN the sky is over the player, from five rays
    /// of at most <see cref="ProbeM"/> metres - straight up from the eye and
    /// from the car's roof (0.4 each), and three toward the sun from the roof
    /// (0.2 between them) - and nothing else. No GPU meter: WebGL has no
    /// asynchronous read-back, and a meter kept on the GPU is two more passes
    /// per frame on a phone. The rays cost nothing there and give the same
    /// answer on every device. They see colliders only, so a tree's leaves
    /// (billboards, no collider - only the trunks have one) never close the
    /// sky: no pumping down a tree-lined road. A tunnel in the venue's table
    /// (TrackCatalog.tunnels) is a roof whatever the rays find.
    ///
    /// WHAT IT DOES: by day the target is 1 + <see cref="Strength"/> x (1 -
    /// openness), at most <see cref="MaxGain"/> (+1.26 stops); scaled by the
    /// hour's daylight, so at night it is 1 (a tunnel at night is its lamps).
    /// The eye goes dark slowly and bright fast - <see cref="RiseTau"/> into a
    /// tunnel, <see cref="FallTau"/> out of it - so a tunnel opens up over a
    /// couple of seconds and its exit blooms and settles, and a gantry
    /// flicking over the car in a fifth of a second moves it by a hair.
    ///
    /// Play mode only (PSXGlobals.Update ticks it); the tools set the settled
    /// value for a pose with <see cref="SteadyFor"/>. PSX_ADAPT=0 in a tool's
    /// environment holds it at 1 (the before-picture).
    /// </summary>
    public static class ExposureAdapt
    {
        /// <summary>The gain a fully covered place asks for by day, over 1.</summary>
        public const float Strength = 1.4f;
        /// <summary>The most the eye opens: +1.26 stops.</summary>
        public const float MaxGain = 2.4f;
        /// <summary>(parkwaytunnel, PSX_TUNNEL2) the most the eye opens in a
        /// stage bore: the owner's Parkway tunnel is DARK, punctuated by its
        /// wall lamps, with the far portal's daylight bright - not a bore
        /// opened up to daylight grey (an overcast hour's fill took it to x10).
        /// Lower also means less bloom at the exit.</summary>
        public const float TunnelCap = 1.6f;
        /// <summary>(tunnel2b) With round 2's tunnel (TunnelHeadlights.On) the eye opens further in the bore, x2.4:
        /// the far portal glows bright against the dark bore (the real tunnel's look), the headlights carry the road.
        /// Play time.</summary>
        public static float TunnelCap3 = 2.4f;
        static float Cap => TunnelHeadlights.On ? TunnelCap3 : TunnelCap;
        /// <summary>Seconds (time constant) to open up in the dark, and to
        /// close down in the light.</summary>
        public const float RiseTau = 1.2f, FallTau = 0.35f;
        /// <summary>How far each ray looks for a roof.</summary>
        public const float ProbeM = 40f;
        const float UpWeight = 0.4f, SunWeight = 0.2f / 3f;
        /// <summary>The sun rays fan this far either side of the sun.</summary>
        const float SunFanDeg = 10f;

        /// <summary>The tools' switch: PSX_ADAPT=0 holds the eye at 1.</summary>
        public static bool Enabled => System.Environment.GetEnvironmentVariable("PSX_ADAPT") != "0";

        /// <summary>
        /// (eyes 12-21, LAB "woodseye") THE WOODS AT A CLEAR NOON ARE A CAMERA STOP TOO DARK. The harsh sun (TimeOfDay.HarshSunFill)
        /// keeps a third of the sky's light and sets the hour's exposure on an open, sunlit road - but a mountain stage runs through
        /// woods, where little is sunlit: his Bat Cave frames have 27 to 43 % of their pixels under 40 of 255 and a mean of 57 to 66;
        /// his own photographs of such roads 11 % and 96 to 125. A camera there opens up. The rays above see colliders only, so no leaf
        /// ever opened this eye. Here it is one gain for a mountain stage by a clear day - constant, so nothing pumps - and none at
        /// night, at dusk, in rain, in a tunnel, in Charlotte or at the beach. It lifts the stage's road with everything else, and the
        /// roads are the owner's colours: OLD until he has seen it. PSX_WOODSEYE=1 / 0.
        /// </summary>
        public static bool Woods { get; set; } = System.Environment.GetEnvironmentVariable("PSX_WOODSEYE") == "1";
        public static float WoodsGain = 1.45f;
        static float WoodsFor(float fill, float night) =>
            Woods && FoliageLook.Stage && Seasons.Now.region == ClimateRegion.Mountains
                ? Mathf.Lerp(1f, WoodsGain, Mathf.Clamp01((1f - (fill > 0f ? fill : 1f)) / (1f - TimeOfDay.HarshSunFill)) * (1f - Mathf.Clamp01(night))) : 1f;

        /// <summary>This frame's settled value, the openness it was read
        /// from, whether the venue's tunnel table said "roof", and the
        /// adaptation as it stands (for the play check's trace).</summary>
        public static float Target { get; private set; } = 1f;
        public static float Openness { get; private set; } = 1f;
        public static bool Tunnel { get; private set; }
        public static float Current { get; private set; } = 1f;

        static readonly RaycastHit[] hits = new RaycastHit[16];
        static int pathHint = -1;

        /// <summary>NEW GAME's tunnel (NewGameIntro): an eye held where it is (negative = none) - the bore's black
        /// before the headlights - and the bore the intro's car is in (it knows it from the bake's points; the
        /// reverse twin's path metres do not match the catalogue's tunnel table).</summary>
        public static float Scripted = -1f;
        public static bool ForceTunnel;

        /// <summary>A scene has loaded: the eye starts adapted to the open sky.</summary>
        public static void Reset()
        {
            Current = 1f; Target = 1f; Openness = 1f; Tunnel = false; pathHint = -1;
        }

        /// <summary>The settled gain for an openness, by daylight (0 night .. 1 day).</summary>
        public static float TargetFor(float openness, float day) =>
            Mathf.Min(MaxGain, 1f + Strength * (1f - Mathf.Clamp01(openness)) * Mathf.Clamp01(day));

        /// <summary>
        /// The settled gain with the hour's SKY FILL (PSXGlobals.dayFill, the
        /// harsh sun - TimeOfDay.HarshSunFill; review 2026-09-29). Under an
        /// open sky a sunlit hour now keeps only part of its sky light, so the
        /// shade beside a sunlit road is darker - but inside a tunnel or under
        /// a deck the ONLY light is that sky light, and a fixed eye would take
        /// the whole cut there too (the Little Switzerland bore measured 44 to
        /// 38 on its road at a fill of 0.5, under the plan's 40-90 for its
        /// walls). An eye adapts to what it stands in: it opens by the fill's
        /// inverse in proportion to how closed-in it is, so a tunnel keeps the
        /// light it had while the open shade outside gets the harsh sun. At a
        /// fill of 1 (every other hour, and any scene without an hour) this is
        /// <see cref="TargetFor(float, float)"/> exactly.
        /// </summary>
        public static float TargetFor(float openness, float day, float fill)
        {
            float closed = 1f - Mathf.Clamp01(openness);
            float f = fill > 0f ? Mathf.Clamp(fill, 0.1f, 1f) : 1f;
            return TargetFor(openness, day) * Mathf.Lerp(1f, 1f / f, closed * Mathf.Clamp01(day));
        }

        /// <summary>One step of the eye toward <paramref name="target"/>.</summary>
        public static float Step(float current, float target, float dt)
        {
            float tau = target > current ? RiseTau : FallTau;
            return target + (current - target) * Mathf.Exp(-Mathf.Max(0f, dt) / tau);
        }

        /// <summary>How open the sky is over <paramref name="eye"/> and the car
        /// (0 roofed .. 1 open): the five rays (see the class summary).
        /// <paramref name="car"/> may be null (on foot): its rays start at
        /// the eye.</summary>
        public static float OpennessAt(Vector3 eye, Transform car, Vector3 toSun)
        {
            Vector3 roof = car != null ? car.position + Vector3.up * 1.4f : eye;
            float open = 0f;
            if (!Blocked(eye, Vector3.up, car)) open += UpWeight;
            if (!Blocked(roof, Vector3.up, car)) open += UpWeight;
            if (toSun.y > 0.02f)
            {
                Vector3 s = toSun.normalized;
                for (int k = -1; k <= 1; k++)
                {
                    Vector3 d = Quaternion.AngleAxis(k * SunFanDeg, Vector3.up) * s;
                    if (!Blocked(roof, d, car)) open += SunWeight;
                }
            }
            else open += 3f * SunWeight;   // no sun to be out of
            return open;
        }

        static bool Blocked(Vector3 from, Vector3 dir, Transform ignore)
        {
            int n = Physics.RaycastNonAlloc(from, dir, hits, ProbeM, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var c = hits[i].collider;
                if (c == null) continue;
                if (ignore != null && c.transform.IsChildOf(ignore)) continue;
                return true;
            }
            return false;
        }

        /// <summary>Is the car inside one of the venue's tunnels (the
        /// catalogue's own table, metres along the path)?</summary>
        static bool InVenueTunnel(Transform car, TrackPath path, TrackCatalog.TrackDef def)
        {
            if (car == null || path == null || path.Count == 0 || def == null || def.tunnels == null) return false;
            pathHint = path.NearestIndex(car.position, pathHint >= 0 && pathHint < path.Count ? pathHint : -1, 40);
            return TrackCatalog.InTunnel(def, pathHint * path.spacing);
        }

        /// <summary>
        /// The frame's adaptation, stepped (PSXGlobals.Update, play mode).
        /// 1 with no hour applied (an interior) or with PSX_ADAPT=0.
        /// </summary>
        public static float Tick(PSXGlobals g, float dt)
        {
            if (g == null || g.tone < 0.5f || !Enabled) { Current = 1f; Target = 1f; return 1f; }
            var cam = Camera.main;
            if (cam == null) return Current;
            var rm = RaceManager.Instance;
            Transform car = rm != null && rm.playerCar != null ? rm.playerCar.transform
                          : ChaseCamera.Active != null ? ChaseCamera.Active.target : null;
            Vector3 toSun = g.sun != null ? -g.sun.transform.forward : Vector3.up;
            float open = OpennessAt(cam.transform.position, car, toSun);
            Tunnel = (rm != null && InVenueTunnel(car, rm.path, RaceHUD.VenueDef())) || ForceTunnel;
            if (Tunnel) open = 0f;
            Openness = open;
            Target = Scripted >= 0f ? Scripted : TargetFor(open, 1f - g.night, g.dayFill);
            if (Scripted < 0f && Tunnel && !ForceTunnel && TunnelLamps.Tunnel2) Target = Mathf.Min(Target, Cap);
            if (Woods && Scripted < 0f && !Tunnel) Target = Mathf.Max(Target, WoodsFor(g.dayFill, g.night));
            Current = Step(Current, Target, dt);
            return Current;
        }

        /// <summary>
        /// The SETTLED adaptation for a pose (the look tools: a frame is a
        /// moment a player has been standing in for a while). The same rays
        /// and the same tunnel table as <see cref="Tick"/>; <paramref name="path"/>
        /// and <paramref name="def"/> may be null.
        /// </summary>
        public static float SteadyFor(Vector3 eye, Transform car, Vector3 toSun, float night,
                                      TrackPath path, TrackCatalog.TrackDef def, float dayFill = 1f)
        {
            if (!Enabled) return 1f;
            pathHint = -1;
            float open = OpennessAt(eye, car, toSun);
            Tunnel = InVenueTunnel(car, path, def);
            if (Tunnel) open = 0f;
            Openness = open;
            Target = TargetFor(open, 1f - night, dayFill);
            if (Tunnel && TunnelLamps.Tunnel2) Target = Mathf.Min(Target, Cap);
            if (Woods && !Tunnel) Target = Mathf.Max(Target, WoodsFor(dayFill, night));
            return Target;
        }
    }
}
