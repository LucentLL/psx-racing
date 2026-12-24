using Unity.Collections;
using Unity.Jobs;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// THE EDGE OF WHAT A BEAM SEES (carshade-1223). The owner on PC138B, 12-23, with LIGHTS STOP AT WALLS on: "headlights
    /// causing strange stepped/jagged shadows while driving".
    ///
    /// The fans (CarLights.Occlusion.cs) measure a car's reach on 64 bearings, 2.34 degrees apart, and each bearing was asked
    /// for itself. Along a rail, a barrier or a rock face BESIDE the road the reach is not one distance: 2.5 m aside it is
    /// 14 m on one bearing, 20 m on the next and 31 m on the one after. So the light ended on a row of arcs, one a bearing: a
    /// saw of teeth metres long, dark on the road in front of the wall and light on the ground behind it. And the reaches
    /// were laid out from where the car is NOW, though measured one to three frames before (1.5 m at 30 m/s): the saw rode
    /// along with the car and jumped back with every batch of rays.
    ///
    /// Now, for the cars whose beams are drawn per pixel (the table, at most eight):
    ///   - two bearings that met the same wall are joined by the straight line between the two points they met (the shader
    ///     turns 1 / reach, linear in the bearing along any straight line): the light ends along the wall, on one line;
    ///     where they met two different things, or one met nothing, there is a gap and an edge as soft as a bearing is wide;
    ///   - a row belongs to the place and the heading its rays were cast from: a shadow lies still in the world while the car
    ///     drives, until the next rays;
    ///   - the camera's own car looks on 256 bearings (0.59 degrees), every frame, level with the road under its wheels and
    ///     not with its body, which dives and squats;
    ///   - a ray that slips through a crack in a wall, or past a post, opens nothing (SlipM);
    ///   - a face or a bank that looks at the lamp is never dark by its own reach.
    /// The pools of the far cars (2 m texels, softened there) keep their 64. LAB row "beamedges"; PSX_BEAM_EDGES=1 / 0.
    /// </summary>
    public partial class CarLights
    {
        public const bool OccEdgesDefault = true;
        public const string OccEdgesEnv = "PSX_BEAM_EDGES";
        public static bool OccEdges = OccEdgesStart();
        static bool OccEdgesStart()
        {
            string e = System.Environment.GetEnvironmentVariable(OccEdgesEnv);
            return string.IsNullOrEmpty(e) ? OccEdgesDefault : e != "0";
        }
        /// <summary>Bearings of the camera's own car; rows the table's cars take at the foot of _PSXHeadVis (64 texels a row,
        /// so a 256 folds into four), and the texture's whole height (PSXHeadlights.cginc HEAD_OCC_ROWS).</summary>
        public const int OwnBins = 256, ViewCars = 16, ViewRowsEach = OwnBins / OccBins, OccTexRows = OccRows + ViewCars * ViewRowsEach;
        /// <summary>A reach that jumps by more than ViewJump (the end of a wall passes from one bearing to the next, half a metre
        /// aside at 50 m) goes there in a few frames (s); one that slides along a wall is taken as measured.</summary>
        public static float ViewJumpS = 0.04f;
        const float ViewJump = 1.3f, ViewJumpM = 0.5f;
        /// <summary>A crack this wide (m) between two points of one wall lets no light through.</summary>
        const float SlipM = 1.2f;

        // this car's own row: signed reaches (minus: a gap between this bearing and the next) of both fans, and their pose
        [System.NonSerialized] float[] vwLo, vwHi, vwRawLo, vwRawHi;
        [System.NonSerialized] ushort[] vwHalf;
        [System.NonSerialized] int vwN;
        [System.NonSerialized] Vector2 vwAt, vwF;
        [System.NonSerialized] Vector3 vwPos;
        [System.NonSerialized] float vwTime;

        static readonly Vector4[] gOccF = new Vector4[MaxLights];
        static readonly int OccFId = Shader.PropertyToID("_PSXHeadOccF");
        static int viewRow;
        static readonly float[] vwTmp = new float[OwnBins];

        // the own car's fan, a batch of its own (the others' comes back when it does)
        static NativeArray<RaycastCommand> ownCmds;
        static NativeArray<RaycastHit> ownHits;
        static NativeArray<Vector3> ownO, ownF, ownR;
        static NativeArray<Vector2> ownDirs;
        static JobHandle ownJob;
        static bool ownPending;
        static CarLights ownCar;
        static int ownSentFrame;
        static float ownSentAt;
        static readonly float[] ownRaw = new float[OwnBins], ownRawHi = new float[OwnBins];
        static readonly int[] ownSrc = new int[OwnBins], ownSrcHi = new int[OwnBins];
        static readonly int[] occSrc = new int[OccBins], occSrcHi = new int[OccBins];
        /// <summary>Rays of the own car's fan last frame, and its main-thread ms (tools).</summary>
        public static int OwnRays { get; private set; }
        public static float OwnMs { get; private set; }

        static bool ViewOn => OccEdges && Occ2;

        internal static void OwnFence() { if (ownPending) ownJob.Complete(); }

        static void OwnDispose()
        {
            if (ownPending) { ownJob.Complete(); ownPending = false; }
            if (ownCmds.IsCreated) { ownCmds.Dispose(); ownHits.Dispose(); ownO.Dispose(); ownF.Dispose(); ownR.Dispose(); ownDirs.Dispose(); }
        }

        /// <summary>The own car's rays: last frame's read if they are back, the next ones sent.</summary>
        static void OwnUpdate(CarLights own)
        {
            OwnRays = 0;
            if (!ViewOn || !OccOn || own == null || own.beams[0] == null || !own.LitNow)
            {
                if (ownPending && ownJob.IsCompleted) { ownJob.Complete(); ownPending = false; }
                if (!ownPending) ownCar = null;
                OwnMs = 0f;
                return;
            }
            var clock = System.Diagnostics.Stopwatch.StartNew();
            bool wait = ToolOccSnap || !OccAsync || Time.realtimeSinceStartup - ownSentAt > 1f;
            if (ownPending && (wait || (ownJob.IsCompleted && !(OccTestLate > 0 && Time.frameCount - ownSentFrame < OccTestLate)))) OwnCollect();
            if (!ownPending && !(OccStands && !ToolOccSnap && own.vwN == OwnBins))
            {
                if (!ownCmds.IsCreated)
                {
                    ownCmds = new NativeArray<RaycastCommand>(OwnBins * 2, Allocator.Persistent);
                    ownHits = new NativeArray<RaycastHit>(OwnBins * 2, Allocator.Persistent);
                    ownO = new NativeArray<Vector3>(1, Allocator.Persistent); ownF = new NativeArray<Vector3>(1, Allocator.Persistent); ownR = new NativeArray<Vector3>(1, Allocator.Persistent);
                    ownDirs = new NativeArray<Vector2>(OwnBins, Allocator.Persistent);
                    for (int b = 0; b < OwnBins; b++) { float a = ((b + 0.5f) / OwnBins - 0.5f) * 2f * OccHalfDeg * Mathf.Deg2Rad; ownDirs[b] = new Vector2(Mathf.Cos(a), Mathf.Sin(a)); }
                }
                own.OccOrigin(out var o, out var f, out var r);
                own.RoadAxes(ref f, ref r);
                ownO[0] = o; ownF[0] = f; ownR[0] = r;
                var qp = new QueryParameters(~((1 << 2) | (1 << 10)), false, QueryTriggerInteraction.Ignore, false);
                var fill = new LwFanFillJob { origins = ownO, fwds = ownF, rights = ownR, dirs = ownDirs, dip = Occ2Dip, up = Occ2Up, qp = qp, distance = BeamRange + 4f, cmds = ownCmds }.Schedule(OwnBins * 2, 64);
                ownJob = RaycastCommand.ScheduleBatch(ownCmds, ownHits, 32, 1, fill);
                ownPending = true; ownCar = own; ownSentFrame = Time.frameCount; ownSentAt = Time.realtimeSinceStartup;
                OwnRays = OwnBins * 2;
                Night4PhysicsFence.Ensure();
                JobHandle.ScheduleBatchedJobs();
                if (!OccAsync || ToolOccSnap) OwnCollect();
            }
            OwnMs = (float)clock.Elapsed.TotalMilliseconds;
        }

        /// <summary>Tools (PerfTour "reach"): the own car's rays as they came back, the last batch.</summary>
        public static bool ViewKeep;
        public static string ViewKept { get; private set; }
        static string ViewDump(NativeArray<RaycastHit> hits, int n)
        {
            var sb = new System.Text.StringBuilder();
            for (int b = 0; b < n; b++)
            {
                var h = hits[b]; bool met = h.normal != Vector3.zero;
                sb.Append(b).Append(' ').Append(ownRaw[b].ToString("F2")).Append(' ').Append(ownSrc[b]).Append(' ').Append(met ? h.distance.ToString("F2") : "-").Append(' ')
                  .Append(met ? h.normal.ToString("F2").Replace(" ", "") : "-").Append(' ').Append(met && h.collider != null ? h.collider.name.Replace(" ", "_") : "-").Append(met && StreetLights.N4IsThinHit(h) ? " thin" : "").Append(" | ");
            }
            return sb.ToString();
        }

        static void OwnCollect()
        {
            ownJob.Complete();
            ownPending = false;
            var l = ownCar;
            if (l == null) return;
            Vector3 f = ownF[0], up = Vector3.Cross(f, ownR[0]);
            OccReadFan(ownHits, OwnBins, OwnBins, up, ownRawHi, ownSrcHi, null, null);
            OccReadFan(ownHits, 0, OwnBins, up, ownRaw, ownSrc, ownRawHi, ownSrcHi);
            if (ViewKeep) ViewKept = ViewDump(ownHits, OwnBins);
            l.ViewTake(ownHits, OwnBins, ownRaw, ownSrc, ownRawHi, ownSrcHi, ownO[0], f);
        }

        /// <summary>The fan lies on the road, not on the body: the axes through the four wheels' feet while all four stand (a
        /// body that dives under the brakes or squats took the fan down on the road, or over a rail, and back).</summary>
        void RoadAxes(ref Vector3 f, ref Vector3 r)
        {
            if (car == null || !car.AllWheelsGrounded || car.wheelHubs == null || car.wheelHubs.Length < 4) return;
            var h = car.wheelHubs;
            for (int i = 0; i < 4; i++) if (h[i] == null) return;
            var up = transform.up;
            float rf = car.WheelRadiusOf(0), rr = car.WheelRadiusOf(2);
            Vector3 fl = h[0].position - up * rf, fr = h[1].position - up * rf, bl = h[2].position - up * rr, br = h[3].position - up * rr;
            Vector3 along = fl + fr - bl - br, across = fr + br - fl - bl;
            if (along.sqrMagnitude < 0.1f || across.sqrMagnitude < 0.1f) return;
            var u = Vector3.Cross(along, across).normalized;
            if (Vector3.Dot(u, up) < 0.97f) return;
            // the heading stays the lamps'
            f = Vector3.ProjectOnPlane(f, u).normalized;
            r = Vector3.Cross(u, f);
        }

        /// <summary>One fan: the nearest solid on each bearing (OccClear: none), and which hit it was (-1: none). Ground (it looks
        /// up) hides nothing itself: past it <paramref name="beyond"/>, the high fan, answers. A thin thing takes the nearer
        /// reach beside it.</summary>
        static void OccReadFan(NativeArray<RaycastHit> hits, int at, int n, Vector3 up, float[] raw, int[] src, float[] beyond, int[] beyondSrc)
        {
            bool thin = false;
            for (int b = 0; b < n; b++)
            {
                var h = hits[at + b];
                float reach = OccClear; int s = -1;
                var nn = h.normal;
                if (nn != Vector3.zero)
                {
                    if (Vector3.Dot(nn, up) > 0.8f) { if (beyond != null && beyond[b] > h.distance) { reach = beyond[b]; s = beyondSrc[b]; } }
                    else if (StreetLights.N4IsThinHit(h)) { reach = -1f; thin = true; }
                    else { reach = h.distance; s = at + b; }
                }
                raw[b] = reach; src[b] = s;
            }
            if (!thin) return;
            for (int b = 0; b < n; b++)
            {
                if (raw[b] >= 0f) continue;
                int lo = b, hi = b;
                while (hi + 1 < n && raw[hi + 1] < 0f) hi++;
                float sl = lo > 0 ? raw[lo - 1] : OccClear, sr = hi + 1 < n ? raw[hi + 1] : OccClear;
                int ss = sl <= sr ? (lo > 0 ? src[lo - 1] : -1) : (hi + 1 < n ? src[hi + 1] : -1);
                // (one face on both sides of the post: its own line, not the nearer end of it)
                bool line = OccEdges && lo > 0 && hi + 1 < n && src[lo - 1] >= 0 && src[hi + 1] >= 0 && !ViewFar(sl, sr);
                // (a jump there: the nearer face runs on by its own slope, and the light gets at least as far as what the ray met.
                // With the plain nearer reach the last strip of that face lay beyond its own stop line: a dark post on far rock)
                float near = Mathf.Min(sl, sr), slope = 0f;
                if (OccEdges && !line && near < OccClear)
                {
                    int e = sl <= sr ? lo - 1 : hi + 1, e2 = sl <= sr ? lo - 2 : hi + 2;
                    if (e2 >= 0 && e2 < n && raw[e2] > 0f && src[e] >= 0 && src[e2] >= 0 && !ViewFar(raw[e], raw[e2])) slope = Mathf.Max(0f, 1f / raw[e2] - 1f / raw[e]);
                }
                for (int j = lo; j <= hi; j++)
                {
                    if (line) { raw[j] = 1f / Mathf.Lerp(1f / sl, 1f / sr, (j - lo + 1) / (float)(hi - lo + 2)); src[j] = src[j - lo < hi - j ? lo - 1 : hi + 1]; continue; }
                    src[j] = ss; raw[j] = near;
                    if (!OccEdges || near >= OccClear) continue;
                    int steps = sl <= sr ? j - lo + 1 : hi - j + 1;
                    float far = Mathf.Max(1f / Mathf.Max(1f / near - slope * steps, 0.001f), hits[at + j].distance);
                    raw[j] = Mathf.Clamp(far, near, Mathf.Min(near * 1.25f, Mathf.Max(sl, sr)));
                }
                b = hi;
            }
        }

        /// <summary>A few bearings that met nothing between two that met one wall, less than SlipM apart: a crack, a slip past a
        /// post. They get the wall's own line.</summary>
        static void ViewCloseSlips(NativeArray<RaycastHit> hits, int n, float[] raw, int[] src, float da)
        {
            for (int b = 1; b < n - 1; b++)
            {
                if (src[b] >= 0 || src[b - 1] < 0) continue;
                int lo = b - 1, hi = b;
                while (hi < n && src[hi] < 0) hi++;
                if (hi >= n) return;
                if ((hi - lo - 1) * da * Mathf.Min(raw[lo], raw[hi]) < SlipM && ViewJoined(hits, src[lo], src[hi], raw[lo], raw[hi], da))
                    for (int j = b; j < hi; j++)
                    {
                        raw[j] = 1f / Mathf.Lerp(1f / raw[lo], 1f / raw[hi], (j - lo) / (float)(hi - lo));
                        src[j] = src[j - lo < hi - j ? lo : hi];
                    }
                b = hi;
            }
        }

        /// <summary>Did two bearings meet one surface: the points close together for their distance, or each in the plane of the
        /// other (a rail seen along its length; a bend in it allowed for).</summary>
        static bool ViewJoined(NativeArray<RaycastHit> hits, int s0, int s1, float r0, float r1, float da)
        {
            if (s0 < 0 || s1 < 0) return s0 < 0 && s1 < 0;
            if (s0 == s1) return true;
            RaycastHit a = hits[s0], b = hits[s1];
            Vector3 d = b.point - a.point;
            float g = d.magnitude;
            if (g < 4f * da * Mathf.Min(r0, r1) + 0.4f) return true;
            float tol = 0.15f + 0.06f * g;
            return Mathf.Abs(Vector3.Dot(d, a.normal)) < tol && Mathf.Abs(Vector3.Dot(d, b.normal)) < tol;
        }

        /// <summary>New reaches of this car, from the pose their rays were cast from.</summary>
        void ViewTake(NativeArray<RaycastHit> hits, int n, float[] raw, int[] src, float[] rawHi, int[] srcHi, Vector3 o, Vector3 f)
        {
            float now = PictureClock.time, da = 2f * OccHalfDeg * Mathf.Deg2Rad / n;
            var fp = new Vector2(f.x, f.z);
            if (fp.sqrMagnitude < 1e-4f) return;
            fp.Normalize();
            ViewCloseSlips(hits, n, raw, src, da);
            ViewCloseSlips(hits, n, rawHi, srcHi, da);
            ViewBumps(n, raw, src, da);
            ViewBumps(n, rawHi, srcHi, da);
            // fresh: another place, another number of bearings, or nothing known: taken whole (they are what is there)
            bool fresh = vwN != n || vwLo == null || (vwPos - transform.position).sqrMagnitude > OccStaleM * OccStaleM || Vector2.Dot(fp, vwF) < 0.8f || ToolOccSnap;
            if (vwLo == null || vwLo.Length != n) { vwLo = new float[n]; vwHi = new float[n]; vwHalf = new ushort[n * 2]; fresh = true; }
            float k = 1f - Mathf.Exp(-Mathf.Clamp(now - vwTime, 0f, 0.1f) / Mathf.Max(ViewJumpS, 1e-3f));
            // the car has turned since: the old reach on a bearing is the one that lay there in the world
            float turn = fresh ? 0f : Mathf.Atan2(fp.x * vwF.y - fp.y * vwF.x, Vector2.Dot(fp, vwF)) / da;
            if (vwRawLo == null || vwRawLo.Length != n) { vwRawLo = new float[n]; vwRawHi = new float[n]; fresh = true; }
            ViewLone(raw, src, vwRawLo, n, turn, fresh);
            ViewLone(rawHi, srcHi, vwRawHi, n, turn, fresh);
            ViewEase(vwLo, raw, n, k, turn, fresh);
            ViewEase(vwHi, rawHi, n, k, turn, fresh);
            for (int b = 0; b < n; b++)
            {
                if (b < n - 1)
                {
                    if (!ViewJoined(hits, src[b], src[b + 1], raw[b], raw[b + 1], da)) vwLo[b] = -vwLo[b];
                    if (!ViewJoined(hits, srcHi[b], srcHi[b + 1], rawHi[b], rawHi[b + 1], da)) vwHi[b] = -vwHi[b];
                }
                vwHalf[b * 2] = Mathf.FloatToHalf(vwLo[b]); vwHalf[b * 2 + 1] = Mathf.FloatToHalf(vwHi[b]);
            }
            vwN = n; vwAt = new Vector2(o.x, o.z); vwF = fp; vwPos = transform.position; vwTime = now;
        }

        /// <summary>A knob on a face that runs on at both sides of it, under SlipM wide: one or two bearings that fall short of the
        /// ones beside them. It takes the line between those. (Rock beside the road, seen along its length: a ledge a bearing
        /// wide is met in one frame and missed in the next, and the face behind it stood dark for that one frame.)</summary>
        static void ViewBumps(int n, float[] raw, int[] src, float da)
        {
            for (int b = 1; b < n - 1; b++)
                for (int w = 1; w <= 3 && b + w < n; w++)
                {
                    int lo = b - 1, hi = b + w;
                    if (src[lo] < 0 || src[b + w - 1] < 0) break;
                    if (src[hi] < 0) continue;
                    float side = Mathf.Min(raw[lo], raw[hi]);
                    if (ViewFar(raw[lo], raw[hi])) continue;
                    if (w * da * side > SlipM) break;
                    bool bump = true;
                    for (int j = b; j < hi && bump; j++) bump = raw[j] < side;
                    if (!bump) continue;
                    for (int j = b; j < hi; j++)
                    {
                        raw[j] = 1f / Mathf.Lerp(1f / raw[lo], 1f / raw[hi], (j - lo) / (float)(hi - lo));
                        src[j] = src[j - lo < hi - j ? lo : hi];
                    }
                    break;
                }
        }

        /// <summary>One bearing that falls far short of both beside it needs a second look before it cuts the beam: nothing near
        /// its reach there or beside it at the last one, and it takes its neighbours' line this time. (A solid a bearing wide is
        /// 0.4 m across at 40 m; it is dark one refresh later.) <paramref name="last"/>: the last look, as measured.</summary>
        static void ViewLone(float[] raw, int[] src, float[] last, int n, float turn, bool fresh)
        {
            for (int b = 0; b < n; b++) vwTmp[b] = raw[b];
            if (!fresh)
                for (int b = 1; b < n - 1; b++)
                {
                    float r = vwTmp[b], p = vwTmp[b - 1], q = vwTmp[b + 1];
                    if (r >= p || r >= q || !ViewFar(r, p) || !ViewFar(r, q)) continue;
                    int at = Mathf.Clamp(Mathf.RoundToInt(b + turn), 1, n - 2);
                    if (!ViewFar(r, last[at]) || !ViewFar(r, last[at - 1]) || !ViewFar(r, last[at + 1])) continue;
                    raw[b] = 2f / (1f / Mathf.Max(p, 0.05f) + 1f / Mathf.Max(q, 0.05f));
                    src[b] = src[b - 1];
                }
            for (int b = 0; b < n; b++) last[b] = vwTmp[b];
        }

        static bool ViewFar(float a, float b) => a > b * ViewJump + ViewJumpM || b > a * ViewJump + ViewJumpM;

        static void ViewEase(float[] cur, float[] raw, int n, float k, float turn, bool fresh)
        {
            if (fresh) { for (int b = 0; b < n; b++) cur[b] = Mathf.Max(raw[b], 0.05f); return; }
            for (int b = 0; b < n; b++) vwTmp[b] = Mathf.Abs(cur[b]);
            for (int b = 0; b < n; b++)
            {
                float r = Mathf.Max(raw[b], 0.05f);
                int at = Mathf.Clamp(Mathf.RoundToInt(b + turn), 0, n - 1);
                float was = vwTmp[at];
                bool jump = ViewFar(r, was);
                // from one thing met to another that the bearing beside met before: a step in the rock has slid over by one. Taken
                // at once: eased, the face that comes into view behind it stood dark for a frame or two, a post that blinked
                if (jump && r < OccClear * 0.9f && was < OccClear * 0.9f)
                    jump = ViewFar(r, vwTmp[Mathf.Max(at - 1, 0)]) && ViewFar(r, vwTmp[Mathf.Min(at + 1, n - 1)]);
                cur[b] = jump ? 1f / Mathf.Lerp(1f / was, 1f / r, k) : r;
            }
        }

        /// <summary>This car's row at the foot of the texture, and its slot in the table.</summary>
        Vector4 ViewSlot(int n)
        {
            int row = OccRows + viewRow * ViewRowsEach, at = row * OccBins * 2;
            float v = (row + 0.5f) / OccTexRows;
            if (ViewOn && vwN > 0 && (vwPos - transform.position).sqrMagnitude < OccStaleM * OccStaleM)
            {
                System.Array.Copy(vwHalf, 0, occData, at, vwN * 2);
                gOccF[n] = new Vector4(vwF.x, vwF.y, 1f, 0f);
                return new Vector4(v, vwN, vwAt.x, vwAt.y);
            }
            // each bearing for itself, from where the car is now (PC138; and until the first rays of this kind are back)
            if (!ViewOn) vwN = 0;
            var hi = occUp ?? occCur;
            for (int b = 0; b < OccBins; b++)
            {
                occData[at + b * 2] = Mathf.FloatToHalf(-Mathf.Max(occCur != null ? occCur[b] : 0f, 0.05f));
                occData[at + b * 2 + 1] = Mathf.FloatToHalf(-Mathf.Max(hi != null ? hi[b] : 0f, 0.05f));
            }
            var o = OccOriginXZ();
            var f = beams[0] != null ? beams[0].transform.forward : transform.forward;
            gOccF[n] = new Vector4(f.x, f.z, 0f, 0f);
            return new Vector4(v, OccBins, o.x, o.y);
        }
    }
}
