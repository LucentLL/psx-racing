using System.Collections.Generic;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// NIGHT 4 (night round 4, 2026-11-23): A HEADLIGHT LIGHTS ONLY WHAT IT CAN SEE.
    /// The owner, on a PC61 replay of a mountain stage: "why does light go through
    /// walls, highway medians, etc?" - a car round a bend behind a rock wall laid
    /// its pool on the road on the near side of the rock. Neither the per-pixel
    /// beams (PSXHeadlights.cginc) nor NIGHT 3's road pools (CarLights.Pools.cs)
    /// knew of anything in the way.
    ///
    /// Each frame, for every lit car, 64 rays fan out from between its headlamps
    /// at the lamps' height, parallel to the car's own floor (so a steady grade is
    /// no wall), across the beam and its spill (75 degrees either side), batched
    /// on the job threads (RaycastCommand). On each bearing the distance to the
    /// first solid that is not the road rising ahead (a wall, a barrier, a rock
    /// face, a building, a parked thing; cars excluded) is the beam's reach there.
    /// A rising or falling distance eases over about a tenth of a second, so a
    /// wall cutting in slides the light off the road instead of switching it. The
    /// reaches go into one small texture (64 x 128, a row per car), read by the
    /// per-pixel beams (one fetch per beam per pixel inside its spread) and by the
    /// pool splat. A Jersey barrier (0.81 m) stands over a headlamp (0.6-0.7 m):
    /// the far carriageway takes none of the beam. PSX_NIGHT4=0: no occlusion.
    /// </summary>
    public partial class CarLights
    {
        public const int OccBins = 64;
        public const int OccRows = 128;
        /// <summary>The half angle the bins cover (degrees): past the spill's 70.</summary>
        public const float OccHalfDeg = 75f;
        /// <summary>"Nothing in the way" (m): past the beam's range.</summary>
        public const float OccClear = 99f;
        /// <summary>The time a reach takes to follow a change (s).</summary>
        public static float OccEaseS = 0.10f;
        /// <summary>(night5, StreetLights.N4Tight) the time a SHRINKING reach takes: a solid cutting into the beam
        /// takes the light off what lies behind it within about a frame at 60 fps (it took 0.28 s to clear
        /// ground 11 m out from a 99 m reach), while a reach that grows still eases in (no pop).</summary>
        public static float OccShrinkS = 0.01f;
        static Texture2D occTex;   // (12-24) the one written last, of a few (GpuSafe.cs): every push writes, and a frame has pictures before and after one
        static readonly RestRing<Texture2D> occRing = new RestRing<Texture2D>(16, NewOccTex);
        static Texture2D NewOccTex() => new Texture2D(OccBins, OccTexRows, TextureFormat.RGHalf, false, true)   // (R the level fan's reach, G the high fan's)
        { name = "PSXHeadVis", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
        static ushort[] occData;
        static readonly int OccTexId = Shader.PropertyToID("_PSXHeadVis");
        static readonly int OccId = Shader.PropertyToID("_PSXHeadOcc");
        static readonly Vector4[] gOcc = new Vector4[MaxLights];
        /// <summary>Rays cast last frame and their ms (main thread, tools).</summary>
        public static int OccRays { get; private set; }
        public static float OccMs { get; private set; }

        [System.NonSerialized] float[] occCur;
        [System.NonSerialized] int occRow = -1;
        [System.NonSerialized] int occFrame = -1;
        [System.NonSerialized] int occCast = -1;
        [System.NonSerialized] float occAt;

        static bool OccOn => StreetLights.OccOn && lightsOn;

        // ---- LIGHTS STOP AT WALLS (StreetLights.LightWalls, 12-21): TWO FANS ----
        // NIGHT 4's one fan runs 0.45 m under the lamps, level with the car's floor: on a street that rises ahead it met the
        // kerbs and the edges of the pavement (which have a face of their own since the pavement is a solid) and cut the beam
        // there, and what it cut was dark at every height: the trees and the signs over a median barrier too. With LightWalls:
        //   the LEVEL fan starts a hand under the lamps and falls 13 mm a metre (the beam's flat top meets a level road about
        //   45 m out): what stands into it - a Jersey barrier, a rail, a wall, a building, rock - hides the ground behind it;
        //   the HIGH fan rises 5 degrees: what stands into it as well (a wall, a building) hides what is higher too.
        // The shader takes the first for the ground and the second from 5 degrees up (PSXHeadlights.cginc, PSXHeadSees). The
        // nearest solid only (one hit a ray: the same results to read as the one fan's two). A post, a trunk or a pole (under
        // 0.9 m across, as for the street lamps) hides nothing: the bearing behind it takes its neighbours' reach. Where the
        // level fan has come down on the road (45 m out on a level one, nearer where it climbs) the high fan answers for
        // what stands beyond.
        // (carshade-1223) NIGHT 4 alone read one fan by its nearer bearing: the same teeth, longer; with HEADLIGHT SHADOWS: NO STEPS it looks twice too
        static bool Occ2 => StreetLights.LightWalls || OccEdges;
        public const float Occ2UnderM = 0.06f, Occ2Dip = 0.013f, Occ2Up = 0.0875f, Occ2OverGroundM = 0.59f;
        [System.NonSerialized] float[] occUp;
        static int occPendFans = 1;
        static readonly float[] occRaw = new float[OccBins], occRawHi = new float[OccBins];

        /// <summary>The v of this car's row this frame, or -1 (no occlusion known).</summary>
        float OccV => OccOn && occRow >= 0 && occTex != null ? (occRow + 0.5f) / OccTexRows : -1f;

        /// <summary>Round 4b: the fan's rays are cast on the job threads and their hits read on a LATER
        /// frame (never a Complete() that waits); false = the round-4 way (cast and wait, the "before").</summary>
        public static bool OccAsync = System.Environment.GetEnvironmentVariable("PSX_N4_ASYNC") != "0";
        static NativeArray<RaycastCommand> occCmds;
        static NativeArray<RaycastHit> occHits;
        static Unity.Jobs.JobHandle occJob;
        static bool occPending;
        static readonly List<CarLights> occCastCars = new List<CarLights>(64);
        static float[] occCos, occSin;
        static NativeArray<Vector3> occO, occF, occR;
        static NativeArray<Vector2> occDirs;
        static bool occQuitHooked;

        /// <summary>Before a physics step (Night4PhysicsFence): the fan's job finished (its hits read later).</summary>
        internal static void OccFence() { if (occPending) occJob.Complete(); OwnFence(); }

        /// <summary>Every frame from Night4PhysicsFence.Update: rays that are back are read even when
        /// nothing renders; ones out for over a second are finished here, outside any render.</summary>
        internal static void OccUpdateTick()
        {
            if (!occPending) return;
            if (!occJob.IsCompleted && Time.realtimeSinceStartup - occAt0 > 1f) occJob.Complete();
            OccCollect(false);
        }
        static float occAt0;

        static void OccDisposeAll()
        {
            if (occPending) { occJob.Complete(); occPending = false; }
            if (occCmds.IsCreated) occCmds.Dispose();
            if (occHits.IsCreated) occHits.Dispose();
            if (occO.IsCreated) { occO.Dispose(); occF.Dispose(); occR.Dispose(); }
            if (occDirs.IsCreated) occDirs.Dispose();
            OwnDispose();
        }

        /// <summary>Cast every lit car's fan and fill the texture (PushGlobals, after the sort).</summary>
        static void OccUpdate(Camera cam)
        {
            for (int c = 0; c < sorted.Count; c++) sorted[c].occRow = -1;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            if (!OccOn || cam == null || sorted.Count == 0) { OccRays = 0; OccCollect(false); OccMs = (float)clock.Elapsed.TotalMilliseconds; Night4Clock.Occ(OccMs); return; }
            if (!occQuitHooked) { occQuitHooked = true; Application.quitting += OccDisposeAll; }
            if (occCos == null)
            {
                occCos = new float[OccBins]; occSin = new float[OccBins];
                float half = OccHalfDeg * Mathf.Deg2Rad;
                for (int b = 0; b < OccBins; b++) { float a = ((b + 0.5f) / OccBins - 0.5f) * 2f * half; occCos[b] = Mathf.Cos(a); occSin[b] = Mathf.Sin(a); }
            }
            Vector3 eye = cam.transform.position;
            float span = PoolRes * PoolTexelM * 0.5f;
            // 1. the last frame's rays, if the job threads are done with them (never waited for)
            OccCollect(!OccAsync);
            // 2. the rows: a car keeps its row while it stays lit in the window (4b: a row is written only when
            // its reaches change, and the texture goes up only then)
            if (occTex == null)
            {
                occTex = occRing.Next();
                occData = new ushort[OccBins * OccTexRows * 2];
            }
            int cars = 0;
            for (int r = 0; r < OccRows; r++)
            {
                var ow = occRowOwner[r];
                if (ow == null) continue;
                if (!ow.isActiveAndEnabled || !ow.LitNow || (ow.transform.position - eye).sqrMagnitude > span * span || ow.occRowFrame < Time.frameCount - 2)
                { ow.occRowHeld = -1; occRowOwner[r] = null; }
            }
            for (int c = 0; c < sorted.Count; c++)
            {
                var l = sorted[c];
                if ((l.transform.position - eye).sqrMagnitude > span * span) continue;
                if (l.occRowHeld < 0 || occRowOwner[l.occRowHeld] != l)
                {
                    int free = -1;
                    for (int r = 0; r < OccRows; r++) if (occRowOwner[r] == null) { free = r; break; }
                    if (free < 0) continue;
                    occRowOwner[free] = l; l.occRowHeld = free;
                    // (night5, N4Tight) a car whose reaches are unknown or stale (another place, another
                    // moment) starts with NO reach and eases in from its first rays: it never lights, for the
                    // frames its rays are out, ground behind a barrier it has not looked at yet
                    bool stale = OccHoldReach ? l.OccElsewhere(OccRowStaleM) : l.occFrame < Time.frameCount - 8;
                    if (StreetLights.N4Tight && l.occCur != null && stale) System.Array.Clear(l.occCur, 0, OccBins);
                    if (StreetLights.N4Tight && l.occUp != null && stale) System.Array.Clear(l.occUp, 0, OccBins);
                    OccWriteRow(l);
                    occTexDirty = true;
                }
                l.occRow = l.occRowHeld; l.occRowFrame = Time.frameCount;
                cars++;
            }
            if (cars > 0) Shader.SetGlobalTexture(OccTexId, occTex);   // (it goes up once, in OccUpload, with the table's rows)
            // 3. the next rays, while none are out: near cars (80 m) every look, to 250 m every other, past it every fourth
            int total = 0;
            if (!occPending && cars > 0)
            {
                occCastCars.Clear();
                for (int c = 0; c < sorted.Count; c++)
                {
                    var l = sorted[c];
                    if (l.occRow < 0) continue;
                    float d2c = (l.transform.position - eye).sqrMagnitude;
                    int every = d2c < 80f * 80f ? 2 : d2c < 250f * 250f ? 4 : 8;
                    // (beamhold-1223) or its turn has passed: a batch that is out for two frames always comes back on the same
                    // side of the count, and the cars of the other side never had a turn
                    bool due = ToolOccSnap || l.occCur == null || l.occFrame < Time.frameCount - 8 || ((l.occRow + Time.frameCount) % every) == 0
                               || (OccHoldReach && Time.frameCount - l.occFrame >= every);
                    if (OccStands && !ToolOccSnap) due = l.occCur == null;
                    if (due) occCastCars.Add(l);
                }
                int fans = Occ2 ? 2 : 1, perRay = Occ2 ? 1 : 2;   // (rays a bearing, hits a ray)
                total = occCastCars.Count * OccBins * fans;
                if (total > 0)
                {
                    if (!occCmds.IsCreated || occCmds.Length < total)
                    {
                        if (occCmds.IsCreated) occCmds.Dispose();
                        if (occHits.IsCreated) occHits.Dispose();
                        int cap = Mathf.Max(total, OccBins * 48 * fans);
                        occCmds = new NativeArray<RaycastCommand>(cap, Allocator.Persistent);
                        occHits = new NativeArray<RaycastHit>(cap * 2, Allocator.Persistent);
                    }
                    var qp = new QueryParameters(~((1 << 2) | (1 << 10)), false, QueryTriggerInteraction.Ignore, false);
                    int nCars = occCastCars.Count;
                    if (!occO.IsCreated || occO.Length < nCars)
                    {
                        if (occO.IsCreated) { occO.Dispose(); occF.Dispose(); occR.Dispose(); }
                        int capC = Mathf.Max(nCars, 64);
                        occO = new NativeArray<Vector3>(capC, Allocator.Persistent);
                        occF = new NativeArray<Vector3>(capC, Allocator.Persistent);
                        occR = new NativeArray<Vector3>(capC, Allocator.Persistent);
                    }
                    if (!occDirs.IsCreated)
                    {
                        occDirs = new NativeArray<Vector2>(OccBins, Allocator.Persistent);
                        for (int b = 0; b < OccBins; b++) occDirs[b] = new Vector2(occCos[b], occSin[b]);
                    }
                    for (int i = 0; i < nCars; i++)
                    {
                        occCastCars[i].OccOrigin(out var o, out var f, out var r);
                        occO[i] = o; occF[i] = f; occR[i] = r;
                    }
                    // the commands written on the job threads, the rays cast after them: the main thread only schedules
                    var fill = Occ2
                        ? new LwFanFillJob { origins = occO, fwds = occF, rights = occR, dirs = occDirs, dip = Occ2Dip, up = Occ2Up, qp = qp, distance = BeamRange + 4f, cmds = occCmds.GetSubArray(0, total) }
                            .Schedule(total, 64)
                        : new N4FanFillJob { origins = occO, fwds = occF, rights = occR, dirs = occDirs, qp = qp, distance = BeamRange + 4f, cmds = occCmds.GetSubArray(0, total) }
                            .Schedule(total, 64);
                    occPendFans = fans;
                    occJob = RaycastCommand.ScheduleBatch(occCmds.GetSubArray(0, total), occHits.GetSubArray(0, total * perRay), 32, perRay, fill);
                    occPending = true;
                    occAt0 = Time.realtimeSinceStartup; occSentFrame = Time.frameCount;
                    Night4PhysicsFence.Ensure();
                    Unity.Jobs.JobHandle.ScheduleBatchedJobs();
                    if (!OccAsync) OccCollect(true);
                }
            }
            OccRays = total;
            OccMs = (float)clock.Elapsed.TotalMilliseconds;
            Night4Clock.Occ(OccMs);
        }

        static readonly CarLights[] occRowOwner = new CarLights[OccRows];
        static bool occTexDirty;
        [System.NonSerialized] int occRowHeld = -1, occRowFrame = -9;

        static void OccWriteRow(CarLights l)
        {
            if (occData == null || l.occRowHeld < 0) return;
            int o = l.occRowHeld * OccBins * 2;
            if (l.occCur == null) { ushort clear = Mathf.FloatToHalf(StreetLights.N4Tight ? 0f : OccClear); for (int b = 0; b < OccBins * 2; b++) occData[o + b] = clear; return; }
            var hi = Occ2 && l.occUp != null ? l.occUp : l.occCur;
            for (int b = 0; b < OccBins; b++) { occData[o + b * 2] = Mathf.FloatToHalf(l.occCur[b]); occData[o + b * 2 + 1] = Mathf.FloatToHalf(hi[b]); }
        }

        // ---- BEAMS KEEP THEIR REACH (beamhold-1223) ----
        // The owner on PC137, 12-23: "All headlights for all cars flicker at the same time (mostly on Charlotte city races at
        // night)", and in the pause too: his two pictures of one paused moment show every car in the same place and the road
        // ahead lit in one, dark in the other. A reach older than 8 FRAMES counted as another place's and was cleared to
        // nothing, to ease in again (night5). But all cars share one batch of rays, read when the job threads are done with
        // it: in the city that takes two frames and more, a car waits its turn on top, and after any hitch every car on the
        // grid was over 8 frames at once - every beam went out together. An old reach is still the right one while the car is
        // where it was read; only a car that is somewhere else (a teleport, a row it had long ago) starts from nothing.
        // PSX_BEAM_REACH_HOLD=0 (CarLights.OccHoldReach): the 8 frames, as it was.
        public static bool OccHoldReach = System.Environment.GetEnvironmentVariable("PSX_BEAM_REACH_HOLD") != "0";
        public const float OccStaleM = 40f, OccRowStaleM = 6f;
        /// <summary>Since load (tests): reaches read over 8 frames after the one before, and reaches thrown away.</summary>
        public static int OccLate, OccThrown;
        /// <summary>Tests only (0 in the game): a batch counts as back this many frames after it went out, as it does on a busy
        /// machine; a measuring run waits for the graphics card and never sees that. "set:CarLights.OccTestLate:5".</summary>
        public static int OccTestLate;
        static int occSentFrame;
        /// <summary>A pause: every beam keeps the reach it was paused with. The rays that were out when the clock stopped came
        /// back a few frames later and moved each beam once more (12-23: a wall and a verge changed 1.7 s into a pause with
        /// slow rays). A car that has no reach yet still gets one.</summary>
        static bool OccStands => PictureClock.Standing && PictureClock.HoldEases;
        [System.NonSerialized] Vector3 occPos, occDir;
        bool OccElsewhere(float m) => occCur == null || (transform.position - occPos).sqrMagnitude > m * m || Vector3.Dot(transform.forward, occDir) < 0.8f;

        /// <summary>Read the rays that are back (all of them when <paramref name="wait"/>), ease each car's reaches.</summary>
        static void OccCollect(bool wait)
        {
            if (!occPending) return;
            if (!wait && (!occJob.IsCompleted || (OccTestLate > 0 && Time.frameCount - occSentFrame < OccTestLate))) return;
            occJob.Complete();
            occPending = false;
            float now = PictureClock.time;
            bool still = OccStands;
            for (int i = 0; i < occCastCars.Count; i++)
            {
                var l = occCastCars[i];
                if (l == null || (still && l.occCur != null)) continue;
                var up = l.transform.up;
                bool late = l.occCur != null && l.occFrame < Time.frameCount - 8;
                bool snap = l.occCur == null || (OccHoldReach ? l.OccElsewhere(OccStaleM) : late);
                if (late) OccLate++;
                if (snap && l.occCur != null) OccThrown++;
                if (l.occCur == null) l.occCur = new float[OccBins];
                // (night5, N4Tight) no snap: from no reach (above) the first rays ease the light IN, never pop it
                if (snap && StreetLights.N4Tight) { System.Array.Clear(l.occCur, 0, OccBins); if (l.occUp != null) System.Array.Clear(l.occUp, 0, OccBins); snap = false; l.occAt = now - 0.1f; }
                float dtE = Mathf.Min(now - l.occAt, 0.1f);
                float k = snap ? 1f : 1f - Mathf.Exp(-dtE / Mathf.Max(OccEaseS, 1e-3f));
                float kIn = !StreetLights.N4Tight ? k : snap ? 1f : 1f - Mathf.Exp(-dtE / Mathf.Max(OccShrinkS, 1e-3f));
                if (ToolOccSnap) { k = 1f; kIn = 1f; }
                l.occFrame = Time.frameCount; l.occAt = now; l.occPos = l.transform.position; l.occDir = l.transform.forward;
                if (occPendFans == 2)
                {
                    if (l.occUp == null) l.occUp = new float[OccBins];
                    OccReadFan(occHits, (i * 2 + 1) * OccBins, OccBins, up, occRawHi, occSrcHi, null, null);
                    OccReadFan(occHits, i * 2 * OccBins, OccBins, up, occRaw, occSrc, occRawHi, occSrcHi);
                    OccEase(occRawHi, l.occUp, snap, k, kIn);
                    OccEase(occRaw, l.occCur, snap, k, kIn);
                    // (carshade-1223) and its row in the per-pixel table, unless its own finer fan is at it
                    if (OccEdges && l != ownCar) l.ViewTake(occHits, OccBins, occRaw, occSrc, occRawHi, occSrcHi, occO[i], occF[i]);
                    OccWriteRow(l);
                    occTexDirty = true;
                    continue;
                }
                for (int b = 0; b < OccBins; b++)
                {
                    int ci = i * OccBins + b;
                    float reach = OccClear;
                    for (int m = 0; m < 2; m++)
                    {
                        var h = occHits[ci * 2 + m];
                        if (h.normal == Vector3.zero) continue;
                        // the road rising ahead (a sag, the foot of a hill) is the road, not a wall
                        if (Vector3.Dot(h.normal, up) > 0.8f) continue;
                        reach = Mathf.Min(reach, h.distance);
                    }
                    l.occCur[b] = snap ? reach : l.occCur[b] + (reach - l.occCur[b]) * (reach < l.occCur[b] ? kIn : k);
                }
                OccWriteRow(l);
                occTexDirty = true;
            }
            occCastCars.Clear();
        }

        /// <summary>One fan of one car (LightWalls; read by OccReadFan) eased into <paramref name="cur"/>.</summary>
        static void OccEase(float[] raw, float[] cur, bool snap, float k, float kIn)
        {
            for (int b = 0; b < OccBins; b++)
                cur[b] = snap ? raw[b] : cur[b] + (raw[b] - cur[b]) * (raw[b] < cur[b] ? kIn : k);
        }

        /// <summary>The fan's origin (plan x, z) for the shaders: the per-pixel beams and the pools take the
        /// bearing from HERE, the point the reaches were measured from (round 4 took it from each lamp: at a
        /// corner the two lamps' bearings fell either side of it, and half the beam leaked past).</summary>
        internal Vector2 OccOriginXZ()
        {
            OccOrigin(out var o, out _, out _);
            return new Vector2(o.x, o.z);
        }

        /// <summary>Between the two headlamps, a hair under them; the car's own forward and right.</summary>
        void OccOrigin(out Vector3 o, out Vector3 f, out Vector3 r)
        {
            var t = transform;
            f = t.forward; r = t.right;
            var a = beams[0] != null ? beams[0].transform.position : t.position + t.up * 0.65f;
            var b = beams[1] != null ? beams[1].transform.position : a;
            if (Occ2)
            {
                // (LightWalls) a hand under the lamps; a car off its wheels, as high over the ground as it would be on them
                var midL = (a + b) * 0.5f;
                float dropL = Occ2UnderM;
                if (StreetLights.N4FanGround && car != null && !car.AllWheelsGrounded
                    && Physics.Raycast(midL, -t.up, out var gL, 4f, ~((1 << 2) | (1 << 10)), QueryTriggerInteraction.Ignore))
                    dropL = Mathf.Max(Occ2UnderM, gL.distance - Occ2OverGroundM);
                o = midL - t.up * dropL;
                return;
            }
            // LOW: the light that reaches the ground beyond a solid passes it well under the lamps' own
            // height (from 0.85 m to the road 11 m on, a Jersey 5 m out is crossed at 0.47 m), so the fan
            // looks at 0.45 m under the lamps: a solid that tall (a Jersey, a rail, a wall, rock) takes
            // the beam beyond it; a kerb or a low verge does not
            o = (a + b) * 0.5f - t.up * 0.45f;
            // (NIGHT 4 round 3, StreetLights.N4FanGround) AIRBORNE: off its wheels (a crest, a hop, a tool's drop) the car
            // carried the fan as high over the ground as it was itself - 0.45 m up, the fan passed over a Jersey's top and
            // the far carriageway took the beam. A car not on all four wheels stands its fan N4FanOverGroundM over the
            // ground under its lamps (one ray down, only then); on its wheels nothing changes (fix round, D3: and only
            // while NIGHT 4 is on - the pools' origin asks this for every car whether NIGHT 4 is on or not)
            if (StreetLights.Night4 && StreetLights.N4FanGround && car != null && !car.AllWheelsGrounded)
            {
                var mid = (a + b) * 0.5f;
                if (Physics.Raycast(mid, -t.up, out var g, 4f, ~((1 << 2) | (1 << 10)), QueryTriggerInteraction.Ignore))
                {
                    float drop = Mathf.Max(0.45f, g.distance - StreetLights.N4FanOverGroundM);
                    o = mid - t.up * drop;
                }
            }
        }

        /// <summary>The table's occlusion row for slot n (x v, y on).</summary>
        /// <summary>Tools (the cost probe): the per-pixel beams read the reach (false: only the pools do).</summary>
        public static bool OccTable = true;
        static Vector4 OccSlot(CarLights l, int n, bool first)
        {
            if (!OccTable) return Vector4.zero;
            float v = l.OccV;
            if (v < 0f) return Vector4.zero;
            if (Occ2)   // (LightWalls. y: the bearings in its row, PSXHeadlights.cginc PSXHeadSees; CarLights.OccView.cs)
            {
                if (!first) { gOccF[n] = gOccF[n - 1]; return gOcc[n - 1]; }   // (a car's second lamp: the same row)
                if (viewRow >= ViewCars) return Vector4.zero;
                var slot = l.ViewSlot(n);
                viewRow++;
                occTexDirty = true;
                return slot;
            }
            var oxz = l.OccOriginXZ();
            return new Vector4(v, 1f, oxz.x, oxz.y);
        }

        /// <summary>The reaches go up once a push, before anything reads them (the pools are splatted at once).</summary>
        static void OccUpload()
        {
            if (!occTexDirty || occTex == null) return;
            occTexDirty = false;
            occTex = occRing.Next();
            occTex.SetPixelData(occData, 0);
            occTex.Apply(false, false);
            Shader.SetGlobalTexture(OccTexId, occTex);
        }

        static void OccPushTable(int n)
        {
            for (int i = n; i < MaxLights; i++) gOcc[i] = gOccF[i] = Vector4.zero;
            viewRow = 0;
            Shader.SetGlobalVectorArray(OccId, gOcc);
            Shader.SetGlobalVectorArray(OccFId, gOccF);
        }

        /// <summary>Tools (the leak probe): no car in the per-pixel table, every car's light from the pools.</summary>
        public static bool ToolPoolOnly;
        /// <summary>Tools (edit mode, Night4ProdShots: no frames pass, no clock runs): every lit car's fan cast on every
        /// push and its reaches taken whole, not eased.</summary>
        public static bool ToolOccSnap;
        static Vector2 poolOriginAt; static float poolSpanAt;
        internal static void PoolWindowWas(Vector2 o, float span) { poolOriginAt = o; poolSpanAt = span; }
        /// <summary>Tools: the pool splat's R (the beams' light, before the halogen) at p, or -1.</summary>
        public static float PoolAt(Vector3 p)
        {
            if (poolTex == null || !poolTex.IsCreated() || poolSpanAt <= 0f) return -1f;
            int x = Mathf.FloorToInt((p.x - poolOriginAt.x) / PoolTexelM), z = Mathf.FloorToInt((p.z - poolOriginAt.y) / PoolTexelM);
            if (x < 0 || z < 0 || x >= PoolRes || z >= PoolRes) return -1f;
            var req = UnityEngine.Rendering.AsyncGPUReadback.Request(poolTex, 0, x, 1, z, 1, 0, 1, TextureFormat.RGBAFloat, null);
            req.WaitForCompletion();
            return req.hasError ? -1f : req.GetData<Color>()[0].r;
        }

        /// <summary>Tools (the leak probe, night5): every bearing's reach set clear (the worst case: open road
        /// before), as the next rays find the solids again.</summary>
        public void ToolOccClear()
        {
            if (occCur == null) occCur = new float[OccBins];
            for (int b = 0; b < OccBins; b++) occCur[b] = OccClear;
            if (occUp != null) for (int b = 0; b < OccBins; b++) occUp[b] = OccClear;
            occFrame = Time.frameCount; occAt = PictureClock.time; occPos = transform.position; occDir = transform.forward;
            OccWriteRow(this); occTexDirty = true;
        }

        /// <summary>Tools (night5): this car's fan has a row and reaches from rays of the last few frames.</summary>
        public bool OccKnownNow => occRow >= 0 && occCur != null && occFrame >= Time.frameCount - 8;

        /// <summary>Tools (night5): the fan's origin over the ground under it, and what one ray on the bearing toward p
        /// (parallel to the car's floor, as the fan casts) hits first.</summary>
        public string ToolFanProbe(Vector3 p)
        {
            OccOrigin(out var o, out _, out _);
            var up = transform.up;
            float gh = Physics.Raycast(o + up * 0.5f, -up, out var g, 5f, ~((1 << 2) | (1 << 10)), QueryTriggerInteraction.Ignore) ? Vector3.Distance(o, g.point) : -1f;
            var d = p - o; d -= up * Vector3.Dot(d, up);
            var hits = Physics.RaycastAll(o, d.normalized, 40f, ~((1 << 2) | (1 << 10)), QueryTriggerInteraction.Ignore);
            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            var sb = new System.Text.StringBuilder("fan " + gh.ToString("0.00") + " m up; ray:");
            for (int i = 0; i < Mathf.Min(3, hits.Length); i++)
                sb.Append(" " + hits[i].collider.name + "@" + hits[i].distance.ToString("0.0") + "/ny" + Vector3.Dot(hits[i].normal, up).ToString("0.00"));
            return sb.ToString().Replace(',', ' ');
        }

        /// <summary>Tools (night5): the plan distance from the fan's origin to p (m).</summary>
        public float OccPatchDist(Vector3 p)
        {
            OccOrigin(out var o, out _, out _);
            return new Vector2(p.x - o.x, p.z - o.z).magnitude;
        }

        /// <summary>Tools (the leak probe): a car's reach on the bearing toward p (m, eased), or -1.</summary>
        public float OccReachToward(Vector3 p)
        {
            if (occCur == null) return -1f;
            var t = transform;
            var d = p - t.position;
            float a = Mathf.Atan2(Vector3.Dot(d, t.right), Vector3.Dot(d, t.forward));
            float u = 0.5f + a / (2f * OccHalfDeg * Mathf.Deg2Rad);
            int b = Mathf.Clamp(Mathf.FloorToInt(u * OccBins), 0, OccBins - 1);
            return occCur[b];
        }
    }
}
