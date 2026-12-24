using System.Collections.Generic;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// NIGHT 4 (night round 4, 2026-11-23). The owner on NIGHT 3 (PC61, a replay on
    /// a mountain stage): "why does light go through walls, highway medians, etc?";
    /// on the clips: "Why is the sky so black with navy right next to it in one
    /// video. then the next video the sky is foggy and bright on the horizon?"
    ///
    /// A LAMP LIGHTS ONLY WHAT IT CAN SEE. The static lamp field
    /// (StreetLights.Night3.cs) is a top-down splat: nothing blocked it, so a
    /// lamp's pool and glow lay on the far side of a building, a wall, a deck or
    /// a cut. Now each field lamp's view of the ground round it is found ONCE, when
    /// the lamp first joins the field (the tile that holds it streams in, at the
    /// ring's edge): from its head, rays to the ground on 48 bearings x 13 radii
    /// (0 to 40 m), batched on the job threads (RaycastCommand). On each bearing
    /// the ground the head cannot see is kept as up to two shadowed stretches
    /// (where a solid cuts the line, to where the ground beyond it comes back into
    /// view - behind a waist-high barrier that is a metre or two, behind a building
    /// or a wall over the head it is all the rest). They are stored in a small
    /// atlas, a row of 50 texels per lamp (the 48 bearings and a wrap texel either
    /// end), and the splat (Resources/NightSplat/PSXLampSplat pass 0) multiplies
    /// each lamp's pool and glow by what its head sees: one fetch per splat texel,
    /// paid only when the field is splatted (a lamp change). Nothing at run time:
    /// the surfaces still read the field with one fetch. Thin things (posts,
    /// trunks, signal poles: under 0.9 m across) and cars do not block.
    /// PSX_NIGHT4=0: NIGHT 3's field, unblocked.
    ///
    /// ONE NIGHT SKY over the lit city (PSXSky.shader, PSXAtmosphere.cginc): see
    /// <see cref="PushNight4Globals"/>.
    /// </summary>
    public static partial class StreetLights
    {
        /// <summary>The round's one switch (live: the tools flip it in-run).</summary>
        // (11-25, PC67: OFF by default. On the exe the albedo cap below flattens the white lane paint and the paving joints
        //  to the lit asphalt under a lamp and in a beam: the lines vanish. The LAB row stays; PSX_NIGHT4=1 = on for the tools.)
        public static bool Night4 = System.Environment.GetEnvironmentVariable("PSX_NIGHT4") == "1";

        /// <summary>LIGHTS STOP AT WALLS (LIGHTS, 12-21; the owner, 11-23: "why does light go through walls, highway medians,
        /// etc?"; LAB row "lightwalls"). The half of NIGHT 4 that answers him, on its own: what a street lamp's head and a car's
        /// headlamps can SEE, without NIGHT 4's sky and its cap on pale pavements (the cap drew thin dark lines along the lanes
        /// in PC107 - the streetcar's rails, PSXLit - and kept the whole row on OLD). Beside the lamps' views as NIGHT 4 finds them:
        ///   - a car looks twice, not once (CarLights.Occlusion.cs): along its beam's flat top and 5 degrees over it. What is
        ///     beyond a median barrier is dark on the ground and lit over the barrier's top, as in life; a kerb, a pole or the
        ///     road's own rise cuts nothing;
        ///   - a wall's face takes the light that falls in FRONT of it (PSXLamps.cginc reads the field two metres out along the
        ///     face's normal), so its far side is dark and its near side is not eaten by its own shadow;
        ///   - a lamp counts as at most N4HeadOverGroundM over its own ground, so the lamps on a bridge give nothing to the street
        ///     under it; and a surface that looks up from over a lamp's head (the bridge over a lit street) takes nothing.
        /// PSX_LIGHTWALLS=1: on. Off: nothing here runs.</summary>
        public static bool LightWalls = System.Environment.GetEnvironmentVariable("PSX_LIGHTWALLS") == "1";
        // ---- NOTHING TO THE CARD FROM INSIDE A CAMERA, AND NOTHING BY DAY (GPUCRASH, 12-24) ----
        // PC140 froze the graphics card in Charlotte by day with NIGHT 4 and LIGHTS STOP AT WALLS on and nothing else (nvlddmkm 153),
        // and ran clean over the same twelve places with every other row on and these two off. Everything NIGHT 4 does beyond a few
        // numbers ran inside the callback of the frame's first camera (one of the paint's reflection faces): the lamps' rays, the whole
        // 4000-texel atlas or its rows, the surface means' blits, mips and copies, their read-back and 2300 materials changed. By day
        // no lamp is lit and no picture reads any of it. First cure (1100f795): all of it in Update (Night4PhysicsFence, the first
        // Update of the frame), before anything of that frame is drawn, and by day only the lamps' rays, nothing to the card. It did
        // NOT hold (one run by day, 65 s), nor did PC140's way without its means and uploads (a driver error after 22 s). What was left
        // by day in both, against the clean runs: the rays on the job threads, the empty field cleared again after each batch, and a
        // few numbers no shader uses by day. Not one of them hands the card anything it reads, so WHY it helps the card to fall over
        // is not known. Therefore, second cure:
        //   - BOTH ROWS REST WHILE THE STREET LAMPS ARE OFF (n4Rest): no ray, no batch, no gathering of their own, the shaders' numbers
        //     zero - the very state of the three clean runs with both rows off, and the same picture, for by day there is nothing of
        //     theirs to see. They wake when the hour lights the lamps, and find every view and mean at once, as at a load.
        //     (A car's own beams are cut by walls whenever ITS lamps are on, by day in the rain too: CarLights.Occlusion.cs.)
        //   - AWAKE, NO RAY OF THE STREET LAMPS ON THE JOB THREADS (N4Jobs): the threads that also record the pictures. While driving
        //     N4SliceMs a frame on the main thread; at a load or a jump at once.
        // PSX_N4_SAFE=0: as in PC140. PSX_N4_JOBS=1: the rays on the job threads. PSX_N4_DAY=1: no rest by day (tests).
        const int N4MeanDrip = 64;
        public static readonly bool N4Safe = System.Environment.GetEnvironmentVariable("PSX_N4_SAFE") != "0";
        static bool n4InUpdate, n4Force, n4MeanHeld;
        static float n4CityAt = -99f;
        static int n4SeenV = -1;
        static float n4SeenAt = -99f;
        static bool N4SafeNow => N4Safe && Application.isPlaying && !N4ToolEdit;
        /// <summary>Not here: this call stands inside a camera's callback, the work is done in Update.</summary>
        static bool N4NotHere => N4SafeNow && !n4InUpdate;
        /// <summary>The lamps are off: nothing of NIGHT 4 goes to the card.</summary>
        static bool N4Quiet => N4SafeNow && !StreetOn;
        static readonly bool N4Day = System.Environment.GetEnvironmentVariable("PSX_N4_DAY") == "1";
        static readonly bool N4Jobs = !N4Safe || System.Environment.GetEnvironmentVariable("PSX_N4_JOBS") == "1";
        /// <summary>Main-thread milliseconds a frame may spend casting lamps' rays while driving.</summary>
        public static float N4SliceMs = 0.6f;
        static bool n4Rest;
        /// <summary>The street lamps' half of the two rows is at work: a row is on and the lamps are lit (else as if both were off).</summary>
        static bool N4Awake => OccOn && !n4Rest;
        /// <summary>Asked at every camera and every Update, before anything of the two rows is.</summary>
        static void N4RestTick(float night)
        {
            bool rest = N4SafeNow && !N4Day && !StreetOn && night <= 0.001f;
            if (rest == n4Rest) return;
            n4Rest = rest;
            n4Backlog = false; n4Waiting = 0; n4WasOn = false;
            if (!OccOn) return;
            if (!rest) { n4EyeKnown = false; N4TouchNow(); }
            Debug.Log("[StreetLights] NIGHT 4 / LIGHTS STOP AT WALLS " + (rest ? "rest: the street lamps are off" : "awake: the street lamps are on"));
        }

        /// <summary>The LAB row's default.</summary>
        public static bool LightWallsDefault => false;
        /// <summary>The lamps' views and the cars' reaches are found and used (NIGHT 4, or LIGHTS STOP AT WALLS alone).</summary>
        public static bool OccOn => Night4 || LightWalls;
        public const float N4HeadOverGroundM = 10.5f;
        static readonly int LightWallsId = Shader.PropertyToID("_PSXLightWalls");
        static readonly RaycastHit[] lwDown = new RaycastHit[12];
        /// <summary>The ground under a lamp's head: the highest thing under it that is wide and looks up (LightWalls only: a
        /// post-top lamp's own post was its "ground" and its light was sought at the height of its head).</summary>
        static float LwGround(Vector3 pos)
        {
            int n = Physics.RaycastNonAlloc(pos + Vector3.down * 0.3f, Vector3.down, lwDown, 60f, N4Mask, QueryTriggerInteraction.Ignore);
            float best = float.NegativeInfinity;
            for (int i = 0; i < n; i++)
            {
                if (lwDown[i].normal.y < 0.5f || lwDown[i].point.y < best || N4IsThinHit(lwDown[i])) continue;
                best = lwDown[i].point.y;
            }
            return float.IsNegativeInfinity(best) ? pos.y - 9f : best;
        }
        static float[] lwGround = new float[0];
        static Vector3[] lwAt = new Vector3[0];
        /// <summary>A lamp's ground for its view and its splat: LightWalls' own (looked for once, and again when the lamp's
        /// view is found: <paramref name="fresh"/>, the tiles round it standing), or the entry's.</summary>
        static float N4GroundOf(int slot, ref Entry e, bool fresh)
        {
            if (LightWalls)
            {
                if (lwGround.Length < entries.Length)
                {
                    int was = lwGround.Length;
                    System.Array.Resize(ref lwGround, entries.Length);
                    System.Array.Resize(ref lwAt, entries.Length);
                    for (int i = was; i < lwGround.Length; i++) lwGround[i] = float.NaN;
                }
                if (fresh || float.IsNaN(lwGround[slot]) || (lwAt[slot] - e.pos).sqrMagnitude > 0.01f) { lwGround[slot] = LwGround(e.pos); lwAt[slot] = e.pos; }
                return lwGround[slot];
            }
            if (!e.groundKnown)
            {
                e.groundKnown = true;
                e.ground = Physics.Raycast(e.pos + Vector3.down * 0.3f, Vector3.down, out var gh, 60f, ~(1 << 2), QueryTriggerInteraction.Ignore) ? gh.point.y : e.pos.y - 9f;
            }
            return e.ground;
        }

        // ---- (round 3, 12-07: NIGHT 4 to production, the Afterdark study's step 2) ----
        /// <summary>THE MEANS IN ONE BATCH, AT THE LOAD OR THE SWITCH. With NIGHT 4 on, every PSXLit material's means are
        /// measured in ONE batch (N4MeansBatch) at the city's first frame - inside the load - or in the frame NIGHT 4 is
        /// switched on (25 ms for 127 materials in the editor; night5 drained them 64 a frame, PC68's exe six frames of
        /// 40-70 ms), and the materials that appear later (streamed tiles' copies) in small batches read back
        /// asynchronously. The lamps' views are found at the city's first look as night5 found them (every lamp
        /// standing at once). (Fix round, 12-07: round 3 found the views and the means while NIGHT 4 was OFF too, so a
        /// flip mid-drive had nothing left to find - but the default-OFF game then paid for a feature it does not show,
        /// at every load and in the background by day: all of it now runs only while NIGHT 4 is on, and OFF is
        /// mountain-nm's to the line. A flip mid-drive still finds the ring's views at once, night5's way.)
        /// PSX_N4_PRELOAD=0: night5's means, 64 a frame.</summary>
        public static bool N4Preload = System.Environment.GetEnvironmentVariable("PSX_N4_PRELOAD") != "0";
        /// <summary>A SHORT PENUMBRA (PSXLampSplat pass 0): a lamp's VISIBILITY is blended between the two bearings either
        /// side of a point, where the bilinear read blended the shadow's START (a solid's shadow was a hard slanted
        /// wedge), and (fix round, 12-07) each 2 m texel of the field holds its COVERAGE - the share of a 4 x 4 grid over
        /// it and its neighbours' near halves the lamp sees, less half, doubled - not its least-lit corner: the corners
        /// made each texel lit or dark and PSX/Lit's bilinear read drew a shadow's edge as a staircase of 2 m steps
        /// (round 3's bearing blend alone left it as it was). The edge is now a ramp about 2 m wide that starts at the
        /// solid's line, as the corners' did. PSX_N4_PENUMBRA=0: night5's corners and wedges.</summary>
        public static bool N4Penumbra = System.Environment.GetEnvironmentVariable("PSX_N4_PENUMBRA") != "0";
        /// <summary>THE CAP BY A SURFACE'S OWN MEAN on facades and the prop atlas (PSXLit): a facade by its COLUMN's mean
        /// (night5 read the column at the texel's own height: the window rows and the wall rows each capped to the same
        /// level, the facade's pattern flattened), an atlas prop by its CELL's mean (a mipped copy of the sheet; night5
        /// took the whole sheet's mean, or with none measured the cell's middle texel). Pushed as _PSXNight4.w 3.
        /// PSX_N4_CELLMEANS=0: night5's reads.</summary>
        public static bool N4CellMeans = System.Environment.GetEnvironmentVariable("PSX_N4_CELLMEANS") != "0";
        /// <summary>AN AIRBORNE CAR'S FAN (CarLights.OccOrigin): a car off its wheels carried its fan as high over the
        /// ground as it was itself (a crest, a hop, a tool's drop), over a Jersey's top: the far carriageway lit. The fan
        /// of a car not on all four wheels stands N4FanOverGroundM over the ground under its lamps. PSX_N4_FANGROUND=0.</summary>
        public static bool N4FanGround = System.Environment.GetEnvironmentVariable("PSX_N4_FANGROUND") != "0";
        public static float N4FanOverGroundM = 0.25f;
        /// <summary>Tools (edit mode: Editor/Night4ProdShots): the views and the means are found outside play too.</summary>
        public static bool N4ToolEdit;
        /// <summary>Tools: the last look that found lamps at once (the load, a jump, a switch): lamps and ms.</summary>
        public static int N4SyncLamps { get; private set; }
        public static float N4SyncMs { get; private set; }

        // ---- the static field's occlusion ----
        public const int N4Bearings = 48;
        const int N4Block = N4Bearings + 2;        // + a wrap texel either end
        const int N4PerRow = 80;                   // lamps per atlas row (4000 texels)
        static readonly float[] N4Radii = { 1.5f, 3f, 4.5f, 6f, 8f, 10f, 12.5f, 15f, 18f, 22f, 27f, 33f, 40f };
        /// <summary>"Nothing in the way" (m): past the glow's reach, near it, so a bearing's
        /// shadow edge interpolates to its neighbour's over half a bearing.</summary>
        public const float N4Clear = 45f;
        /// <summary>A thing narrower than this (m) across in plan casts no shadow in the field.</summary>
        public const float N4ThinM = 0.9f;
        static Texture2D n4Atlas;
        static ushort[] n4Data;
        static int n4Rows;
        static bool n4Dirty;
        static Vector4[] n4Vis = new Vector4[0];   // per registry slot x bearing, flattened
        static bool[] n4Known = new bool[0];
        static Vector3[] n4At = new Vector3[0];
        static readonly List<int> n4Todo = new List<int>();
        /// <summary>Lamps a look finds while driving (the rest wait for the next look, half a second on).</summary>
        public static int N4LampsPerLook = 24;
        static bool n4Backlog, n4EyeKnown;
        static Vector3 n4LastEye;
        /// <summary>Field lamps waiting for the tiles round them (not splatted yet).</summary>
        static int n4Waiting;
        static readonly Dictionary<EntityId, bool> n4Thin = new Dictionary<EntityId, bool>();
        /// <summary>Rays cast for the field's occlusion since load, and the last batch's ms (tools).</summary>
        public static int N4Rays { get; private set; }
        public static float N4LastMs { get; private set; }
        public static int N4Shadowed { get; private set; }
        static readonly int LampVisId = Shader.PropertyToID("_LampVis");

        /// <summary>Layers that cast the field's shadows: everything but the cars (2) and the
        /// foliage (10: city tree crowns, median plants), whose own colliders are none or thin.</summary>
        public static int N4Mask => ~((1 << 2) | (1 << 10));

        /// <summary>Is this collider thin in plan (a post, a trunk, a signal pole): no shadow.</summary>
        /// <summary>(4b) By the hit's id first: hit.collider is a managed lookup, a thousand of them a lamp.</summary>
        internal static bool N4IsThinHit(in RaycastHit hit)
        {
            var id = hit.colliderEntityId;
            if (n4Thin.TryGetValue(id, out bool t)) return t;
            return N4IsThin(hit.collider, id);
        }

        internal static bool N4IsThin(Collider c, EntityId id)
        {
            if (c == null) return true;
            if (n4Thin.TryGetValue(id, out bool t)) return t;
            var b = c.bounds;
            t = Mathf.Max(b.size.x, b.size.z) < N4ThinM || c.isTrigger;
            if (n4Thin.Count > 200000) n4Thin.Clear();
            n4Thin[id] = t;
            return t;
        }

        /// <summary>The atlas slot of a lamp: u of its first bearing's texel (texels, block start + 1)
        /// and v (0..1, its row's centre); -1 when NIGHT 4 is off or the lamp has no view yet.</summary>
        static Vector2 N4Slot(int slot)
        {
            if (!N4Awake || n4Atlas == null || slot >= n4Known.Length || !n4Known[slot] || (n4Dirty && N4SafeNow)) return new Vector2(-1f, 0f);   // (dirty: goes up in the next Update, then splatted again)
            int col = slot % N4PerRow, row = slot / N4PerRow;
            if (row >= n4Rows) return new Vector2(-1f, 0f);
            float W = N4PerRow * N4Block;
            return new Vector2((col * N4Block + 1f) / W, (row + 0.5f) / n4Rows);
        }

        /// <summary>The splat's atlas constants (PSXLampSplat pass 0: _SplatR.z = bearings / atlas width).</summary>
        static float N4UScale => (float)N4Bearings / (N4PerRow * N4Block);

        /// <summary>Find the view of every lit field lamp that has none (N3BuildMesh, before the mesh).</summary>
        static void N4UpdateVis()
        {
            // (fix round) only while NIGHT 4 is on, as night5 (round 3 found them while it was off too: the OFF game paid)
            if (!N4Awake || !(Application.isPlaying || N4ToolEdit)) { n4WasOn = false; return; }
            if (N4NotHere) return;
            // (night5) NIGHT 4 SWITCHED ON in the middle of a drive (it starts OFF; the LAB row): every lamp that
            // has no view yet is found at once, as at a load - the 24-a-look budget would have left lamps NIGHT 3
            // had lit dark, to come on one by one down the street
            bool flippedOn = !n4WasOn && N4FlipAll;
            n4WasOn = true;
            if (n4Known.Length < entries.Length)
            {
                System.Array.Resize(ref n4Known, entries.Length);
                System.Array.Resize(ref n4At, entries.Length);
                System.Array.Resize(ref n4Vis, entries.Length * N4Bearings);
            }
            n4Todo.Clear();
            n4Waiting = 0;
            var world = City.CityWorld.Active;
            for (int i = 0; i < high; i++)
            {
                ref Entry e = ref entries[i];
                if (!e.used || !e.field || e.kind != Kind.Street) continue;
                if (n4Known[i] && (n4At[i] - e.pos).sqrMagnitude < 0.01f) continue;
                // only once every tile its light reaches is standing (a building on the next tile
                // over would otherwise be missed for good); until then it is not splatted at all -
                // which happens only at the ring's edge, past the far plane
                // (4b) a lamp found waiting is asked again only once the ring has changed
                if (world != null)
                {
                    if (n4WaitSeen.Length < entries.Length) System.Array.Resize(ref n4WaitSeen, entries.Length);
                    int liveNow = world.LiveTiles + 1;
                    if (n4WaitSeen[i] == liveNow) { n4Waiting++; continue; }
                    if (!N4NeighboursLive(world, e.pos)) { n4WaitSeen[i] = liveNow; n4Waiting++; continue; }
                    n4WaitSeen[i] = 0;
                }
                n4Todo.Add(i);
            }
            // A BUDGET while driving: a tile row streaming in at the ring's edge (past the far plane) is
            // found 24 lamps a look (~7 ms on the job threads, measured 0.27 ms a lamp in a 1000-lamp load);
            // at a load or a jump (a replay cut, a teleport, the first look) the whole ring at once
            n4Backlog = false;
            var camN = Camera.main;
            Vector3 eyeN = camN != null ? camN.transform.position : Vector3.zero;
            // (round 3) a city's first look is the load (a second city in one process too)
            bool newCity = !ReferenceEquals(world, n4LookCity);
            n4LookCity = world;
            bool jumped = !n4EyeKnown || newCity || (eyeN - n4LastEye).sqrMagnitude > 200f * 200f || flippedOn || !Application.isPlaying;
            if (flippedOn) N4FlipLamps = n4Todo.Count;
            n4LastEye = eyeN; n4EyeKnown = true;
            int perLook = N4LampsPerLook;
            if (!jumped && n4Todo.Count > perLook)
            {
                n4Todo.Sort((a, b) => (entries[a].pos - eyeN).sqrMagnitude.CompareTo((entries[b].pos - eyeN).sqrMagnitude));
                n4Todo.RemoveRange(perLook, n4Todo.Count - perLook);
                n4Backlog = true;
            }
            if (n4Todo.Count == 0) { N4Upload(); return; }
            var clock = System.Diagnostics.Stopwatch.StartNew();
            // 4b: WHILE DRIVING the batch goes to the job threads and is read back on later frames, a few
            // lamps a frame (N4Tick); no SyncTransforms (the tiles' colliders stand from the physics step
            // after they do). At a load or a jump (inside the loading screen, a replay cut) it waits as before.
            if (!jumped && N4Async)
            {
                if (!n4JobPending) N4ScheduleAsync(n4Todo);
                N4LastMs = (float)clock.Elapsed.TotalMilliseconds;
                Night4Clock.View(N4LastMs);
                return;
            }
            // (a batch still out is left to finish: its lamps are found here too, and its read-back
            // skips any lamp already known - no wait inside a render)
            Physics.SyncTransforms();
            // in chunks (a whole ring at load is thousands of lamps: one batch would hold hundreds of MB)
            int shadowed = 0, total = 0;
            for (int c0 = 0; c0 < n4Todo.Count; c0 += 192)
            {
                n4Chunk.Clear();
                for (int c = c0; c < Mathf.Min(n4Todo.Count, c0 + 192); c++) n4Chunk.Add(n4Todo[c]);
                total += N4CastChunk(n4Chunk, ref shadowed);
            }
            N4Rays += total;
            N4Shadowed = shadowed;
            // the atlas rows of every slot just found
            N4EnsureAtlas();
            foreach (int slot in n4Todo) N4WriteRow(slot);
            N4Upload();
            N4LastMs = (float)clock.Elapsed.TotalMilliseconds;
            N4SyncLamps = n4Todo.Count; N4SyncMs = N4LastMs; N4SyncRuns++;
            Night4Clock.View(N4LastMs);
            if (n4Todo.Count >= 50) Debug.Log("[StreetLights] NIGHT 4: the view of " + n4Todo.Count + " lamps (" + total + " rays, " + shadowed + " bearings shadowed) in " + N4LastMs.ToString("0") + " ms; " + n4Waiting + " wait for their tiles");
        }

        /// <summary>Lamps wait for the tiles round them: worth a look again only once the ring changed.</summary>
        static int n4LiveSeen = -1;
        static bool N4WaitingDue()
        {
            if (n4Backlog) return true;
            if (n4Waiting <= 0) return false;
            var w = City.CityWorld.Active;
            int live = w != null ? w.LiveTiles : -1;
            if (live == n4LiveSeen) return false;
            n4LiveSeen = live;
            return true;
        }

        static readonly List<int> n4Chunk = new List<int>();
        /// <summary>One batch of lamps' views (N4UpdateVis): the rays, then each bearing's shadowed stretches.</summary>
        static int N4CastChunk(List<int> todo, ref int shadowed)
        {
            int K = N4Radii.Length, per = N4Bearings * K;
            int total = todo.Count * per;
            if (N4SafeNow && !N4Jobs)
            {
                // (N4Safe) on the main thread, a lamp after the other (a batch still out is dropped: its lamps are among these)
                N4DropAsync();
                N4JobRoom(1);
                foreach (int slot in todo)
                {
                    ref Entry e = ref entries[slot];
                    float eg = N4GroundOf(slot, ref e, true);
                    var h = e.pos + Vector3.down * 0.15f;
                    n4JH[0] = h; n4JG[0] = eg;
                    for (int r = 0; r < per; r++) N4CastOne(r, per);
                    N4ReadLamp(n4Hits, 0, slot, h, eg, ref shadowed);
                }
                return total;
            }
            var cmds = new NativeArray<RaycastCommand>(total, Allocator.TempJob);
            var hits = new NativeArray<RaycastHit>(total * 2, Allocator.TempJob);
            var qp = new QueryParameters(N4Mask, false, QueryTriggerInteraction.Ignore, false);
            var heads = new Vector3[todo.Count];
            var grounds = new float[todo.Count];
            N4Commands(todo, cmds, heads, grounds);
            var job = RaycastCommand.ScheduleBatch(cmds, hits, 64, 2);
            job.Complete();
            for (int t = 0; t < todo.Count; t++) N4ReadLamp(hits, t, todo[t], heads[t], grounds[t], ref shadowed);
            cmds.Dispose(); hits.Dispose();
            return total;
        }

        /// <summary>The rays of a batch of lamps: head to ground on every bearing and radius.</summary>
        static void N4Commands(List<int> todo, NativeArray<RaycastCommand> cmds, Vector3[] heads, float[] grounds)
        {
            int K = N4Radii.Length, per = N4Bearings * K;
            var qp = new QueryParameters(N4Mask, false, QueryTriggerInteraction.Ignore, false);
            for (int t = 0; t < todo.Count; t++)
            {
                ref Entry e = ref entries[todo[t]];
                float eg = N4GroundOf(todo[t], ref e, true);
                // the head a hair under its lens, so the luminaire's own box (if any) is behind the ray
                var h = e.pos + Vector3.down * 0.15f;
                heads[t] = h; grounds[t] = eg;
                for (int b = 0; b < N4Bearings; b++)
                {
                    float a = (b + 0.5f) / N4Bearings * Mathf.PI * 2f;
                    float cx = Mathf.Cos(a), cz = Mathf.Sin(a);
                    for (int k = 0; k < K; k++)
                    {
                        var target = new Vector3(h.x + cx * N4Radii[k], eg, h.z + cz * N4Radii[k]);
                        var d = target - h;
                        float len = d.magnitude;
                        cmds[t * per + b * K + k] = new RaycastCommand(h, d / Mathf.Max(len, 1e-4f), qp, len + 1.0f);
                    }
                }
            }
        }

        /// <summary>One lamp's view from its rays' hits (lamp t of a batch): each bearing's shadowed stretches.</summary>
        static readonly float[] n4LenK = new float[16];
        static void N4ReadLamp(NativeArray<RaycastHit> hits, int t, int slot, Vector3 h, float gy, ref int shadowed)
        {
            int K = N4Radii.Length, per = N4Bearings * K;
            // (round 3) the ray's length to each radius' target is the same on every bearing: once a lamp, not 624 times
            float dyL = h.y - gy;
            for (int k = 0; k < K; k++) n4LenK[k] = Mathf.Sqrt(N4Radii[k] * N4Radii[k] + dyL * dyL);
            for (int b = 0; b < N4Bearings; b++)
            {
                // per radius: lit, or the plan distance of what cut the line
                float s1 = N4Clear, e1 = 99f, s2 = N4Clear, e2 = 99f;
                int runs = 0; bool inShadow = false; float lastBlockedR = 0f;
                for (int k = 0; k < K; k++)
                {
                    int ci = t * per + b * K + k;
                    float len = n4LenK[k];
                    bool blocked = false; float hitR = 0f;
                    // the nearest hit that is neither thin nor the ground itself
                    // (round 3: the cheap tests first - most rays end on their own target, past len - 0.6, and need no
                    // collider lookup; the same hits are kept as before)
                    float best = float.MaxValue; RaycastHit bh = default;
                    for (int m = 0; m < 2; m++)
                    {
                        var hit = hits[ci * 2 + m];
                        float hd = hit.distance;
                        if (hd >= best || hd >= len - 0.6f) continue;
                        if (hit.normal == Vector3.zero) continue;   // (no hit)
                        if (N4IsThinHit(hit)) continue;
                        best = hd; bh = hit;
                    }
                    if (best < float.MaxValue && best < len - 0.6f)
                    {
                        // ground rising toward the target is ground, not a wall
                        bool groundRise = bh.normal.y > 0.65f && Mathf.Abs(bh.point.y - gy) < 2.5f;
                        if (!groundRise)
                        {
                            blocked = true;
                            hitR = new Vector2(bh.point.x - h.x, bh.point.z - h.z).magnitude;
                        }
                    }
                    if (blocked && !inShadow)
                    {
                        // the shadow starts just past what cut the line (its face stays lit)
                        float lo = k > 0 ? N4Radii[k - 1] : 0f;
                        float st = Mathf.Clamp(hitR + 0.3f, lo, N4Radii[k]);
                        if (runs == 0) { s1 = st; e1 = 99f; } else if (runs == 1) { s2 = st; e2 = 99f; } else e2 = 99f;
                        // a third run joins the second (conservative: dark to its end)
                        inShadow = true;
                        runs++;
                    }
                    if (blocked) lastBlockedR = N4Radii[k];
                    if (!blocked && inShadow)
                    {
                        float back = 0.5f * (lastBlockedR + N4Radii[k]);
                        if (runs == 1) e1 = back;
                        else if (runs == 2) e2 = back;
                        else e2 = back;   // (a third run: the second stretches over it)
                        inShadow = false;
                    }
                }
                if (runs > 0) shadowed++;
                n4Vis[slot * N4Bearings + b] = new Vector4(s1, e1, s2, e2);
            }
            n4Known[slot] = true;
            n4At[slot] = entries[slot].pos;
        }


        // ---- 4b: the street-lamp view while driving, off the main thread ----
        /// <summary>false = round 4's way (24 lamps found in one frame, waited for: the "before").</summary>
        public static bool N4Async = System.Environment.GetEnvironmentVariable("PSX_N4_ASYNC") != "0";
        /// <summary>Main-thread milliseconds a frame may spend reading lamps' rays back.</summary>
        public static float N4ReadBudgetMs = 0.25f;
        static bool n4JobPending;
        static int[] n4WaitSeen = new int[0];
        static NativeArray<Vector3> n4JH;
        static NativeArray<float> n4JG, n4RadiiN;
        static NativeArray<Vector2> n4Dirs;
        static Unity.Jobs.JobHandle n4Job;
        static NativeArray<RaycastCommand> n4Cmds;
        static NativeArray<RaycastHit> n4Hits;
        static readonly List<int> n4JobSlots = new List<int>();
        static Vector3[] n4JobHeads = new Vector3[0];
        static float[] n4JobGrounds = new float[0];
        static int n4JobRead;
        static readonly HashSet<int> n4RowsTouched = new HashSet<int>();
        static RestRing<Texture2D> n4Staging;   // (12-24) a texture a row, not one written again for each (GpuSafe.cs)
        static int n4StagingW;
        static bool n4QuitHooked;

        static int n4SliceAt, n4SliceN;   // the rays cast so far of the batch on the main thread, and all of it (0: it is on the job threads)
        static readonly RaycastHit[] n4Two = new RaycastHit[2];

        /// <summary>One ray of a batch of lamps, on the main thread (the same ray, mask and two hits as the job's).</summary>
        static void N4CastOne(int index, int per)
        {
            int K = N4Radii.Length, t = index / per, rem = index - t * per, b = rem / K, k = rem - b * K;
            var h = n4JH[t];
            var c = n4Dirs[b];
            var d = new Vector3(h.x + c.x * N4Radii[k], n4JG[t], h.z + c.y * N4Radii[k]) - h;
            float len = d.magnitude;
            int n = Physics.RaycastNonAlloc(h, d / Mathf.Max(len, 1e-4f), n4Two, len + 1.0f, N4Mask, QueryTriggerInteraction.Ignore);
            n4Hits[index * 2] = n > 0 ? n4Two[0] : default;
            n4Hits[index * 2 + 1] = n > 1 ? n4Two[1] : default;
        }

        /// <summary>Room for a batch of <paramref name="lamps"/> lamps (no batch may be out).</summary>
        static void N4JobRoom(int lamps)
        {
            int per = N4Bearings * N4Radii.Length, total = lamps * per;
            if (!n4QuitHooked) { n4QuitHooked = true; Application.quitting += N4DropAsync; }
            if (!n4Cmds.IsCreated || n4Cmds.Length < total)
            {
                if (n4Cmds.IsCreated) n4Cmds.Dispose();
                if (n4Hits.IsCreated) n4Hits.Dispose();
                int cap = Mathf.Max(total, per * N4LampsPerLook);
                n4Cmds = new NativeArray<RaycastCommand>(cap, Allocator.Persistent);
                n4Hits = new NativeArray<RaycastHit>(cap * 2, Allocator.Persistent);
            }
            if (!n4JH.IsCreated || n4JH.Length < lamps)
            {
                if (n4JH.IsCreated) { n4JH.Dispose(); n4JG.Dispose(); }
                int capL = Mathf.Max(lamps, N4LampsPerLook);
                n4JH = new NativeArray<Vector3>(capL, Allocator.Persistent);
                n4JG = new NativeArray<float>(capL, Allocator.Persistent);
            }
            if (!n4Dirs.IsCreated)
            {
                n4Dirs = new NativeArray<Vector2>(N4Bearings, Allocator.Persistent);
                for (int b = 0; b < N4Bearings; b++) { float a = (b + 0.5f) / N4Bearings * Mathf.PI * 2f; n4Dirs[b] = new Vector2(Mathf.Cos(a), Mathf.Sin(a)); }
                n4RadiiN = new NativeArray<float>(N4Radii, Allocator.Persistent);
            }
        }

        static void N4ScheduleAsync(List<int> todo)
        {
            int per = N4Bearings * N4Radii.Length, total = todo.Count * per;
            N4JobRoom(todo.Count);
            n4JobSlots.Clear(); n4JobSlots.AddRange(todo);
            if (n4JobHeads.Length < todo.Count) { n4JobHeads = new Vector3[todo.Count]; n4JobGrounds = new float[todo.Count]; }
            for (int t = 0; t < todo.Count; t++)
            {
                ref Entry e = ref entries[todo[t]];
                float eg = N4GroundOf(todo[t], ref e, true);
                var h = e.pos + Vector3.down * 0.15f;
                n4JobHeads[t] = h; n4JobGrounds[t] = eg;
                n4JH[t] = h; n4JG[t] = eg;
            }
            n4SliceAt = 0; n4SliceN = 0;
            if (N4SafeNow && !N4Jobs)
            {
                // (N4Safe) no job: N4Tick casts them, a few a frame
                n4Job = default; n4SliceN = total;
                n4JobPending = true; n4JobRead = 0;
                n4JobAt = Time.realtimeSinceStartup;
                return;
            }
            // the commands on the job threads as well: the main thread only schedules
            var fill = new N4FieldFillJob
            {
                heads = n4JH, grounds = n4JG, dirs = n4Dirs, radii = n4RadiiN,
                qp = new QueryParameters(N4Mask, false, QueryTriggerInteraction.Ignore, false), cmds = n4Cmds.GetSubArray(0, total),
            }.Schedule(total, 128);
            n4Job = RaycastCommand.ScheduleBatch(n4Cmds.GetSubArray(0, total), n4Hits.GetSubArray(0, total * 2), 64, 2, fill);
            Night4PhysicsFence.Ensure();
            Unity.Jobs.JobHandle.ScheduleBatchedJobs();
            n4JobPending = true;
            n4JobAt = Time.realtimeSinceStartup;
            n4JobRead = 0;
        }

        /// <summary>Before a physics step (Night4PhysicsFence): the lamps' job finished (read back later).</summary>
        internal static void N4Fence() { if (n4JobPending) n4Job.Complete(); }

        /// <summary>Every frame from Night4PhysicsFence.Update, whether or not anything renders (paused,
        /// a menu over the city, the photo view, a tool stepping frames by hand): a batch that is back is
        /// read; one out for more than a second is finished here, OUTSIDE any render. Lamps never stay
        /// half found because nothing drew.</summary>
        internal static void N4UpdateTick()
        {
            if (N4SafeNow)
            {
                n4InUpdate = true;
                try { N4SafeTick(); } finally { n4InUpdate = false; }
                return;
            }
            if (!n4JobPending) return;
            if (!n4Job.IsCompleted && Time.realtimeSinceStartup - n4JobAt > 1f) n4Job.Complete();
            N4Tick();
        }
        static float n4JobAt;

        /// <summary>(N4Safe) All of NIGHT 4's work for the frame, before its first picture; the cameras' callbacks only read.</summary>
        static void N4SafeTick()
        {
            N4RestTick(Mathf.Clamp01(Shader.GetGlobalFloat(NightGlobalId)));
            if (!N4Awake) { N4DropAsync(); n4WasOn = false; }   // (at rest, or switched off with a batch out: it is dropped, nothing of it goes up)
            else
            {
                if (n4JobPending && !n4Job.IsCompleted && Time.realtimeSinceStartup - n4JobAt > 1f) n4Job.Complete();
                N4Tick();
                // the lamps changed (or a switch): their views, at most twice a second as the field's own gathering
                if (n4SeenV != n3Version && (n4Force || Time.unscaledTime - n4SeenAt > 0.5f))
                {
                    n4SeenAt = Time.unscaledTime;
                    int was = N4SyncRuns;
                    N4UpdateVis();
                    if (N4SyncRuns != was) N4TouchNow();   // (found: gathered and splatted with them this frame)
                    n4SeenV = n3Version;
                }
                n4Force = false;
                // the lamps came on: what was found by day goes up now
                if (StreetOn && n4Dirty && n4Atlas != null) { N4Upload(); N4TouchNow(); n4SeenV = n3Version; n4Force = false; }
            }
            if (!n4Rest) N4MeanTick();
        }
        static int N4SyncRuns;
        /// <summary>Self-test (Editor/Night4SelfTest): one lamp's view found the WHILE-DRIVING way - scheduled on
        /// the job threads and read back only through the Update path (N4UpdateTick), nothing rendered - within
        /// <paramref name="maxTicks"/> ticks. Returns the ticks it took (-1: never collected).</summary>
        public static int N4TestBackgroundBatch(int handle, int maxTicks)
        {
            int slot = handle & 0xFFFF;
            if (n4Known.Length < entries.Length)
            {
                System.Array.Resize(ref n4Known, entries.Length);
                System.Array.Resize(ref n4At, entries.Length);
                System.Array.Resize(ref n4Vis, entries.Length * N4Bearings);
            }
            n4Known[slot] = false;
            Physics.SyncTransforms();
            N4ScheduleAsync(new List<int> { slot });
            for (int k = 0; k < maxTicks; k++)
            {
                N4UpdateTick();
                if (!n4JobPending && n4Known[slot]) return k + 1;
                System.Threading.Thread.Sleep(5);
            }
            return -1;
        }

        /// <summary>Tests: a batch is out or being read back.</summary>
        public static bool N4BatchOut => n4JobPending;

        /// <summary>A jump or a load while a batch is out: wait for it (its lamps are found again with the rest).</summary>
        static void N4DropAsync()
        {
            if (n4JobPending) { n4Job.Complete(); n4JobPending = false; n4JobSlots.Clear(); }
        }

        /// <summary>Every frame (PushN3): once the job threads are done, read a few lamps back within the
        /// budget; when the batch is all read, its atlas rows go up (a row each, not the atlas) and the
        /// field is splatted again with them.</summary>
        static void N4Tick()
        {
            if (N4NotHere || !n4JobPending || !n4Job.IsCompleted) return;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            n4Job.Complete();   // (done: costs nothing)
            int shadowed = 0, per = N4Bearings * N4Radii.Length;
            if (n4SliceAt < n4SliceN)
            {
                do { N4CastOne(n4SliceAt++, per); }
                while (n4SliceAt < n4SliceN && ((n4SliceAt & 15) != 0 || clock.Elapsed.TotalMilliseconds < N4SliceMs));
                if (n4SliceAt < n4SliceN) { Night4Clock.Tick((float)clock.Elapsed.TotalMilliseconds); return; }   // (read when all are cast)
                clock.Restart();
            }
            N4EnsureAtlasRows();
            while (n4JobRead < n4JobSlots.Count)
            {
                int t = n4JobRead++;
                int slot = n4JobSlots[t];
                if (slot < high && entries[slot].used && !(slot < n4Known.Length && n4Known[slot] && (n4At[slot] - entries[slot].pos).sqrMagnitude < 0.01f)) N4ReadLamp(n4Hits, t, slot, n4JobHeads[t], n4JobGrounds[t], ref shadowed);
                if (clock.Elapsed.TotalMilliseconds > N4ReadBudgetMs) break;
            }
            if (n4JobRead >= n4JobSlots.Count)
            {
                n4JobPending = false;
                N4EnsureAtlas();
                n4RowsTouched.Clear();
                foreach (int slot in n4JobSlots) { if (slot < high) { N4WriteRowData(slot); n4RowsTouched.Add(slot / N4PerRow); } }
                N4UploadRows(n4RowsTouched);
                N4Rays += n4JobSlots.Count * N4Bearings * N4Radii.Length;
                n4JobSlots.Clear();
                N4Touch();   // the lamps join the splat at its next gathering
            }
            Night4Clock.Tick((float)clock.Elapsed.TotalMilliseconds);
        }

        static void N4EnsureAtlasRows() { }

        /// <summary>One lamp's row into the CPU copy only (the upload is per row, N4UploadRows).</summary>
        static void N4WriteRowData(int slot)
        {
            bool dirty = n4Dirty;
            N4WriteRow(slot);
            n4Dirty = dirty;
        }

        /// <summary>The touched rows to the GPU, one 4000-texel row each (a whole-atlas Apply was ~4 MB).</summary>
        static void N4UploadRows(HashSet<int> rows)
        {
            if (n4Atlas == null) return;
            if (N4Quiet) { n4Dirty = true; return; }   // (by day: whole, when the lamps come on)
            if (n4Dirty) { N4Upload(); return; }   // (a new or grown atlas goes up whole)
            int W = N4PerRow * N4Block;
            if (n4Staging == null || n4StagingW != W)
            {
                n4Staging?.Clear();
                n4StagingW = W;
                n4Staging = new RestRing<Texture2D>(64, () => new Texture2D(W, 1, TextureFormat.RGBAHalf, false, true) { hideFlags = HideFlags.DontSave, filterMode = FilterMode.Point });
            }
            var row = new ushort[W * 4];
            foreach (int r in rows)
            {
                if (r >= n4Rows) continue;
                System.Array.Copy(n4Data, r * W * 4, row, 0, W * 4);
                var one = n4Staging.Next();
                one.SetPixelData(row, 0);
                one.Apply(false, false);
                Graphics.CopyTexture(one, 0, 0, 0, 0, W, 1, n4Atlas, 0, 0, 0, r);
            }
        }

        static bool N4NeighboursLive(City.CityWorld world, Vector3 p)
        {
            const float r = 42f;
            return world.TileLive(new Vector2(p.x - r, p.z - r)) && world.TileLive(new Vector2(p.x + r, p.z - r))
                && world.TileLive(new Vector2(p.x - r, p.z + r)) && world.TileLive(new Vector2(p.x + r, p.z + r));
        }

        static bool n4WasOn, n4SeenOn, n4SeenTight, n4SeenPen = true, n4SeenLW;
        static Object n4LookCity;

        // ---- (night5) THE SURFACE MEANS for NIGHT 4's cap ----
        // The cap limits a surface's MEAN, so each PSXLit material's colour texture (and a road base's base and
        // gutter) is averaged ONCE on the GPU - blitted to 128 x 128, its mips made, the 1 x 1 read back
        // asynchronously - and set on the material (_PSXN4Mean*, w 1). 1148 of the art's textures carry no mips,
        // so the shader's last-mip fetch alone was the texel itself (the PC67 look). Materials are looked for
        // when a city comes up, when the dress changes, 10 s later, and when NIGHT 4 is switched on; at most
        // N4MeanPerFrame textures go to the GPU a frame. Runtime only: no asset, no bake input changes.
        static readonly HashSet<Material> n4MeanAsked = new HashSet<Material>();
        static readonly Queue<Material> n4MeanQueue = new Queue<Material>();
        static Object n4MeanCity; static int n4MeanDress = -99; static float n4MeanAgainAt = -1f; static bool n4MeanForce;
        public static int N4MeanPerFrame = 8, N4MeanPerFrameFast = 64;
        static int n4MeanFastLeft;
        /// <summary>Tools: materials given a mean, the last scan's ms.</summary>
        public static int N4MeanDone { get; private set; }
        public static float N4MeanScanMs { get; private set; }
        static readonly int MeanId = Shader.PropertyToID("_PSXN4Mean"), MeanRBId = Shader.PropertyToID("_PSXN4MeanRB"), MeanGId = Shader.PropertyToID("_PSXN4MeanG");
        static readonly int MainTexId = Shader.PropertyToID("_MainTex"), RBTexId = Shader.PropertyToID("_RoadBaseTex"), GTexId = Shader.PropertyToID("_GutterTex"), RBOnId = Shader.PropertyToID("_RoadBaseOn");

        static void N4MeanTick()
        {
            // (PC68, the coordinator) nothing at all while NIGHT 4 is off, which is its default: no material scan, no
            // blits. Switched on (or a city coming up with it on) the scan runs at once and the queue drains
            // N4MeanPerFrameFast a frame, so the paint is back within a few frames of the flip, not a second later.
            // (round 3, N4Preload) all in one batch (N4MeansBatch) at the city's first frame - the load - or at the
            // switch, and the few materials that appear later in small batches read back asynchronously (fix round:
            // only while NIGHT 4 is on, as night5; off, nothing at all)
            if (!(Application.isPlaying || N4ToolEdit) || !N4PaintKeep || !Night4 || N4NotHere) return;
            var city = City.CityWorld.Active;
            if (city == null) return;
            if (N4Preload) { N4MeanTickBatched(city); return; }
            bool scan = n4MeanForce, fast = n4MeanForce;
            if (!ReferenceEquals(city, n4MeanCity) || SeasonDress.Worn != n4MeanDress)
            { scan = true; fast = true; n4MeanCity = city; n4MeanDress = SeasonDress.Worn; n4MeanAgainAt = Time.unscaledTime + 10f; }
            else if (n4MeanAgainAt > 0f && Time.unscaledTime > n4MeanAgainAt) { scan = true; n4MeanAgainAt = -1f; }
            n4MeanForce = false;
            if (scan)
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                foreach (var m in Resources.FindObjectsOfTypeAll<Material>())
                {
                    if (m == null || !m.HasProperty(MeanId) || !n4MeanAsked.Add(m)) continue;
                    n4MeanQueue.Enqueue(m);
                }
                N4MeanScanMs = (float)clock.Elapsed.TotalMilliseconds;
                Debug.Log("[N4Mean] scan " + N4MeanScanMs.ToString("0.00") + " ms, " + n4MeanQueue.Count + " materials queued, " + n4MeanAsked.Count + " known, " + N4MeanDone + " means read" + (fast ? " (fast)" : ""));
            }
            if (fast) n4MeanFastLeft = n4MeanQueue.Count;
            int per = n4MeanFastLeft > 0 ? N4MeanPerFrameFast : N4MeanPerFrame;
            n4MeanFastLeft = Mathf.Max(0, n4MeanFastLeft - per);
            for (int k = 0; k < per && n4MeanQueue.Count > 0; k++)
            {
                var m = n4MeanQueue.Dequeue();
                if (m == null) continue;
                N4MeanOf(m, MainTexId, MeanId);
                if (m.HasProperty(RBOnId) && m.GetFloat(RBOnId) > 0.5f) { N4MeanOf(m, RBTexId, MeanRBId); N4MeanOf(m, GTexId, MeanGId); }
            }
        }

        static void N4MeanOf(Material m, int texId, int meanId)
        {
            var t = m.HasProperty(texId) ? m.GetTexture(texId) as Texture2D : null;
            if (t == null) return;
            const int S = 128;
            var rt = RenderTexture.GetTemporary(new RenderTextureDescriptor(S, S, RenderTextureFormat.ARGBHalf, 0) { useMipMap = true, autoGenerateMips = true, sRGB = false });
            rt.filterMode = FilterMode.Bilinear;
            Graphics.Blit(t, rt);
            int mip = rt.mipmapCount - 1;
            UnityEngine.Rendering.AsyncGPUReadback.Request(rt, mip, TextureFormat.RGBAFloat, req =>
            {
                RenderTexture.ReleaseTemporary(rt);
                if (req.hasError || m == null) return;
                var c = req.GetData<Color>()[0];
                m.SetVector(meanId, new Vector4(c.r, c.g, c.b, 1f));
                N4MeanDone++;
            });
        }
        // ---- (round 3) THE MEANS IN ONE BATCH ----
        // Every texture a queued material reads (its colour, a road base's base and gutter) is blitted ONCE (a texture
        // shared by many materials is measured once, and remembered for the process) into one 128 x 128 target, its mips
        // made, and the last mip's texel copied into one slot of a small texture; a facade's 16 x 16 mip (a column of 16
        // texels for each of the atlas's 16 looks) into a block of another. Both are read back ONCE for the batch. A prop
        // atlas is kept as a mipped 128 x 128 copy the shader reads at its cell's own mip (no read-back). At the city's
        // first frame the read-back is waited for (inside the load); later batches are collected when they are back.
        static readonly Dictionary<Texture, Vector4> n4TexMean = new Dictionary<Texture, Vector4>();
        static readonly Dictionary<Texture, Vector4[]> n4TexCols = new Dictionary<Texture, Vector4[]>();
        static readonly Dictionary<Texture, RenderTexture> n4AtlasMips = new Dictionary<Texture, RenderTexture>();
        static RenderTexture n4MeanRT;
        static readonly int AtlasMipId = Shader.PropertyToID("_PSXN4AtlasMip");
        static readonly int[] FacMeanIds = FacMeanNames();   // _PSXN4FacMean0..15
        static int[] FacMeanNames() { var a = new int[16]; for (int i = 0; i < 16; i++) a[i] = Shader.PropertyToID("_PSXN4FacMean" + i); return a; }
        public const int N4AtlasMipPx = 128;
        sealed class N4MeanBatch
        {
            public UnityEngine.Rendering.AsyncGPUReadbackRequest slots, cols;
            public bool hasCols;
            public RenderTexture slotsRT, colsRT;
            public readonly List<Texture> one = new List<Texture>(), fac = new List<Texture>();
            public readonly List<Material> mats = new List<Material>();
        }
        static readonly List<N4MeanBatch> n4MeanOut = new List<N4MeanBatch>();
        /// <summary>Tools: the last batch's materials, textures measured, and ms (main thread, the read-back waited for when it was).</summary>
        public static int N4BatchMats { get; private set; }
        public static int N4BatchTex { get; private set; }
        public static float N4BatchMs { get; private set; }

        static int n4MeanLive = -1; static float n4MeanLiveAt = -99f;
        static readonly List<Texture> n4Dead = new List<Texture>();
        static void N4MeanTickBatched(Object city)
        {
            bool scan = n4MeanForce, wait = n4MeanForce;
            if (!ReferenceEquals(city, n4MeanCity) || SeasonDress.Worn != n4MeanDress)
            {
                // (fix round, D10) another city: the last one's copies and means go (their textures may be gone), all measured again
                if (!ReferenceEquals(city, n4MeanCity)) N4MeansRelease();
                if (!ReferenceEquals(city, n4MeanCity)) n4CityAt = Time.unscaledTime;
                scan = true; wait = true; n4MeanCity = city; n4MeanDress = SeasonDress.Worn; n4MeanAgainAt = Time.unscaledTime + 10f;
            }
            else if (n4MeanAgainAt > 0f && Time.unscaledTime > n4MeanAgainAt) { scan = true; n4MeanAgainAt = -1f; }
            // (fix round, D6) the tiles changed (a streamed tile's runtime copies: the barriers', the rail's ballast and
            // signs): the materials not yet measured, at most every 2 s, read back asynchronously (a scan is 0.2-0.4 ms)
            var cw = city as City.CityWorld;
            int live = cw != null ? cw.LiveTiles : -1;
            if (!scan && live != n4MeanLive && Time.unscaledTime - n4MeanLiveAt > 2f) { scan = true; n4MeanLive = live; n4MeanLiveAt = Time.unscaledTime; }
            n4MeanForce = false;
            // (N4Safe) by day nothing is measured and no material changed; what was asked for waits for the lamps
            if (N4Quiet) { n4MeanHeld |= scan; scan = wait = false; }
            else if (n4MeanHeld) { n4MeanHeld = false; scan = true; wait = Time.unscaledTime - n4CityAt < 5f; }   // (the load's own first seconds: at once)
            // the batches out: applied when back
            for (int i = n4MeanOut.Count - 1; i >= 0; i--)
                if (n4MeanOut[i].slots.done && (!n4MeanOut[i].hasCols || n4MeanOut[i].cols.done)) { N4MeanApply(n4MeanOut[i]); n4MeanOut.RemoveAt(i); }
            if (!scan)
            {
                if (N4SafeNow && !N4Quiet && n4MeanQueue.Count > 0) N4MeansBatch(false, N4MeanDrip);
                return;
            }
            var clock = System.Diagnostics.Stopwatch.StartNew();
            // (fix round, D10) a source texture destroyed (unloaded): its copy released, its entries gone
            n4Dead.Clear();
            foreach (var kv in n4AtlasMips) if (kv.Key == null) n4Dead.Add(kv.Key);
            foreach (var kv in n4TexMean) if (kv.Key == null) n4Dead.Add(kv.Key);
            foreach (var kv in n4TexCols) if (kv.Key == null) n4Dead.Add(kv.Key);
            foreach (var t in n4Dead)
            {
                if (n4AtlasMips.TryGetValue(t, out var am) && am != null) { if (N4SafeNow) Object.Destroy(am); else { am.Release(); Object.DestroyImmediate(am); } }
                n4AtlasMips.Remove(t); n4TexMean.Remove(t); n4TexCols.Remove(t);
            }
            n4MeanAsked.RemoveWhere(m => m == null);
            foreach (var m in Resources.FindObjectsOfTypeAll<Material>())
            {
                if (m == null || !m.HasProperty(MeanId) || !n4MeanAsked.Add(m)) continue;
                n4MeanQueue.Enqueue(m);
            }
            N4MeanScanMs = (float)clock.Elapsed.TotalMilliseconds;
            int queued = n4MeanQueue.Count;
            if (queued > 0) N4MeansBatch(wait || !Application.isPlaying, N4SafeNow && !wait ? N4MeanDrip : int.MaxValue);
            if (queued > 0 || wait)
                Debug.Log("[N4Mean] scan " + N4MeanScanMs.ToString("0.00") + " ms, " + queued + " materials (" + N4BatchTex + " textures new) in one batch " + N4BatchMs.ToString("0.0") + " ms" + (wait ? " (waited: the load or the switch)" : "") + ", " + n4MeanAsked.Count + " known");
        }

        /// <summary>(fix round, D10) The means' GPU copies released (the atlases' mipped copies, the measuring target, the
        /// batches still out) and every material forgotten, so the next batch measures them all again: at a new city.
        /// (Switched off they are kept - a flip back on finds them known; nothing is made while NIGHT 4 is off.)</summary>
        static void N4MeansRelease()
        {
            foreach (var b in n4MeanOut)
            {
                if (b.slotsRT != null) { RenderTexture.ReleaseTemporary(b.slotsRT); b.slotsRT = null; }
                if (b.colsRT != null) { RenderTexture.ReleaseTemporary(b.colsRT); b.colsRT = null; }
            }
            n4MeanOut.Clear();
            if (N4SafeNow)
            {
                // (no material keeps a copy that is gone, and the card gives it back when it is done with it)
                if (n4AtlasMips.Count > 0)
                    foreach (var m in n4MeanAsked)
                        if (m != null && m.HasProperty(AtlasMipId) && m.GetTexture(AtlasMipId) != null) { m.SetTexture(AtlasMipId, null); m.SetVector(MeanId, Vector4.zero); }
                foreach (var kv in n4AtlasMips) if (kv.Value != null) Object.Destroy(kv.Value);
            }
            else
            foreach (var kv in n4AtlasMips) if (kv.Value != null) { kv.Value.Release(); Object.DestroyImmediate(kv.Value); }
            n4AtlasMips.Clear();
            n4TexMean.Clear(); n4TexCols.Clear();
            if (n4MeanRT != null) { n4MeanRT.Release(); Object.DestroyImmediate(n4MeanRT); n4MeanRT = null; }
            n4MeanAsked.Clear(); n4MeanQueue.Clear();
            n4MeanCity = null; n4MeanLive = -1;
        }

        static void N4MeansBatch(bool wait, int most = int.MaxValue)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var batch = new N4MeanBatch();
            var oneSeen = new HashSet<Texture>(); var facSeen = new HashSet<Texture>();
            while (n4MeanQueue.Count > 0 && batch.mats.Count < most)
            {
                var m = n4MeanQueue.Dequeue();
                if (m == null) continue;
                batch.mats.Add(m);
                foreach (int texId in new[] { MainTexId, RBTexId, GTexId })
                {
                    if (texId != MainTexId && !(m.HasProperty(RBOnId) && m.GetFloat(RBOnId) > 0.5f)) continue;
                    var t = m.HasProperty(texId) ? m.GetTexture(texId) as Texture2D : null;
                    if (t != null && !n4TexMean.ContainsKey(t) && oneSeen.Add(t)) batch.one.Add(t);
                }
                var main = m.HasProperty(MainTexId) ? m.GetTexture(MainTexId) as Texture2D : null;
                if (main == null) continue;
                if (m.IsKeywordEnabled("PSX_FACADE") && !n4TexCols.ContainsKey(main) && facSeen.Add(main)) batch.fac.Add(main);
                if ((m.IsKeywordEnabled("PSX_ATLAS_RECT") || m.IsKeywordEnabled("PSX_FURNITURE")) && !n4AtlasMips.ContainsKey(main))
                {
                    // the atlas's mipped copy, kept (the shader reads its cell's mip of it)
                    var am = new RenderTexture(new RenderTextureDescriptor(N4AtlasMipPx, N4AtlasMipPx, RenderTextureFormat.ARGBHalf, 0) { useMipMap = true, autoGenerateMips = false, sRGB = false })
                    { name = "PSXN4AtlasMip " + main.name, filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
                    am.Create();
                    Graphics.Blit(main, am);
                    am.GenerateMips();
                    n4AtlasMips[main] = am;
                }
            }
            if (n4MeanRT == null || !n4MeanRT.IsCreated())
            {
                n4MeanRT = new RenderTexture(new RenderTextureDescriptor(128, 128, RenderTextureFormat.ARGBHalf, 0) { useMipMap = true, autoGenerateMips = false, sRGB = false })
                { name = "PSXN4Mean", filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontSave };
                n4MeanRT.Create();
            }
            int last = n4MeanRT.mipmapCount - 1;
            const int SW = 64;
            int rowsN = Mathf.Max(1, (batch.one.Count + SW - 1) / SW);
            var slots = RenderTexture.GetTemporary(new RenderTextureDescriptor(SW, rowsN, RenderTextureFormat.ARGBHalf, 0) { sRGB = false });
            for (int i = 0; i < batch.one.Count; i++)
            {
                Graphics.Blit(batch.one[i], n4MeanRT);
                n4MeanRT.GenerateMips();
                Graphics.CopyTexture(n4MeanRT, 0, last, 0, 0, 1, 1, slots, 0, 0, i % SW, i / SW);
            }
            batch.slots = UnityEngine.Rendering.AsyncGPUReadback.Request(slots, 0, TextureFormat.RGBAFloat);
            RenderTexture cols = null;
            if (batch.fac.Count > 0)
            {
                // mip 3 of the 128 target is 16 x 16: a column of the facade atlas is one texel wide
                cols = RenderTexture.GetTemporary(new RenderTextureDescriptor(16, 16 * batch.fac.Count, RenderTextureFormat.ARGBHalf, 0) { sRGB = false });
                for (int i = 0; i < batch.fac.Count; i++)
                {
                    Graphics.Blit(batch.fac[i], n4MeanRT);
                    n4MeanRT.GenerateMips();
                    Graphics.CopyTexture(n4MeanRT, 0, 3, 0, 0, 16, 16, cols, 0, 0, 0, 16 * i);
                }
                batch.cols = UnityEngine.Rendering.AsyncGPUReadback.Request(cols, 0, TextureFormat.RGBAFloat);
                batch.hasCols = true;
            }
            batch.slotsRT = slots; batch.colsRT = cols;   // (released once read back)
            N4BatchMats = batch.mats.Count; N4BatchTex = batch.one.Count + batch.fac.Count;
            if (wait)
            {
                batch.slots.WaitForCompletion();
                if (batch.hasCols) batch.cols.WaitForCompletion();
                N4MeanApply(batch);
            }
            else n4MeanOut.Add(batch);
            N4BatchMs = (float)clock.Elapsed.TotalMilliseconds;
        }

        static void N4MeanApply(N4MeanBatch batch)
        {
            if (batch.slotsRT != null) { RenderTexture.ReleaseTemporary(batch.slotsRT); batch.slotsRT = null; }
            if (batch.colsRT != null) { RenderTexture.ReleaseTemporary(batch.colsRT); batch.colsRT = null; }
            if (!batch.slots.hasError)
            {
                var d = batch.slots.GetData<Color>();
                for (int i = 0; i < batch.one.Count && i < d.Length; i++)
                    if (batch.one[i] != null) n4TexMean[batch.one[i]] = new Vector4(d[i].r, d[i].g, d[i].b, 1f);
            }
            if (batch.hasCols && !batch.cols.hasError)
            {
                var d = batch.cols.GetData<Color>();
                for (int f = 0; f < batch.fac.Count; f++)
                {
                    var c16 = new Vector4[16];
                    for (int x = 0; x < 16; x++)
                    {
                        Vector4 s = Vector4.zero;
                        for (int y = 0; y < 16; y++) { int k = (16 * f + y) * 16 + x; if (k < d.Length) s += new Vector4(d[k].r, d[k].g, d[k].b, 0f); }
                        c16[x] = s / 16f; c16[x].w = 1f;
                    }
                    if (batch.fac[f] != null) n4TexCols[batch.fac[f]] = c16;
                }
            }
            foreach (var m in batch.mats)
            {
                if (m == null) continue;
                var main = m.HasProperty(MainTexId) ? m.GetTexture(MainTexId) : null;
                bool atlas = main != null && n4AtlasMips.TryGetValue(main, out var am) && am != null;
                if (main != null && n4TexMean.TryGetValue(main, out var mean)) { mean.w = atlas ? 2f : 1f; m.SetVector(MeanId, mean); N4MeanDone++; }
                if (atlas) m.SetTexture(AtlasMipId, n4AtlasMips[main]);
                if (main != null && n4TexCols.TryGetValue(main, out var c16)) for (int x = 0; x < 16; x++) m.SetVector(FacMeanIds[x], c16[x]);   // (srpbatch 12-22: named vectors, not an array)
                if (m.HasProperty(RBOnId) && m.GetFloat(RBOnId) > 0.5f)
                {
                    var rb = m.GetTexture(RBTexId); var g = m.GetTexture(GTexId);
                    if (rb != null && n4TexMean.TryGetValue(rb, out var mr)) m.SetVector(MeanRBId, mr);
                    if (g != null && n4TexMean.TryGetValue(g, out var mg)) m.SetVector(MeanGId, mg);
                }
            }
        }

        /// <summary>Tools (edit mode, Night4ProdShots): what the city's load does - the view of every field lamp standing
        /// and the means of every PSXLit material, now - with the ms of each.</summary>
        public static string N4PrepareNow(bool views, bool means)
        {
            // (fix round) as a city's load with NIGHT 4 ON finds them (off, nothing is found: OFF = mountain-nm)
            bool was = N4ToolEdit, on = Night4, wasOn = n4WasOn; N4ToolEdit = true; Night4 = true;
            string r = "";
            try
            {
                if (views)
                {
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    n4EyeKnown = false;
                    n4WasOn = true;   // (a load's first look, not a switch)
                    N4UpdateVis();
                    r += "views: " + N4SyncLamps + " lamps found in " + sw.Elapsed.TotalMilliseconds.ToString("0.0") + " ms (" + n4Waiting + " wait for tiles); ";
                }
                if (means)
                {
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    n4MeanForce = true;
                    N4MeanTick();
                    r += "means: " + N4BatchMats + " materials, " + N4BatchTex + " textures in " + sw.Elapsed.TotalMilliseconds.ToString("0.0") + " ms (scan " + N4MeanScanMs.ToString("0.0") + ")";
                }
            }
            finally { N4ToolEdit = was; Night4 = on; n4WasOn = wasOn && on; }
            N4Touch();
            return r;
        }

        /// <summary>Tools (the splat's cost): the static field splatted again now, as a lamp change does (the GPU work only).</summary>
        public static void N4ToolResplat()
        {
            if (n3Tex == null || float.IsNaN(n3Origin.x) || n3Mat == null) return;
            N3Splat(n3Origin, n3Res * N3TexelM);
        }

        /// <summary>Tools: every lamp's view forgotten (NIGHT 4 switched on with nothing found: the PC68 case).</summary>
        public static void N4ForgetViews()
        {
            if (n4Known.Length > 0) System.Array.Clear(n4Known, 0, n4Known.Length);
            n4EyeKnown = false;
            N4Touch();
        }

        /// <summary>Tools: the field lamps standing that have no view yet.</summary>
        public static int N4Unknown()
        {
            int n = 0;
            for (int i = 0; i < high; i++)
            {
                ref Entry e = ref entries[i];
                if (!e.used || !e.field || e.kind != Kind.Street) continue;
                if (i >= n4Known.Length || !n4Known[i]) n++;
            }
            return n;
        }

        /// <summary>(night5) NIGHT 4 switched on mid-drive finds every lamp's view at once (false: the budget's way,
        /// cdf3fc87). PSX_N4_FLIPALL=0.</summary>
        public static bool N4FlipAll = System.Environment.GetEnvironmentVariable("PSX_N4_FLIPALL") != "0";
        /// <summary>Tools: the lamps found at the last switch-on.</summary>
        public static int N4FlipLamps { get; private set; }

        /// <summary>Tools (night5): the field street lamps within r of p that NIGHT 3 lights (on, with light), and how
        /// many of them NIGHT 4 holds back now (no view yet).</summary>
        public static int N4WithheldNear(Vector3 p, float r, out int lit)
        {
            lit = 0; int held = 0;
            for (int i = 0; i < high; i++)
            {
                ref Entry e = ref entries[i];
                if (!e.used || !e.field || !e.on || e.kind != Kind.Street || e.intensity <= 0f) continue;
                if (e.owned && e.owner == null) continue;
                if ((e.pos - p).sqrMagnitude > r * r) continue;
                lit++;
                if (N4Withheld(i)) held++;
            }
            return held;
        }

        /// <summary>Under NIGHT 4 in play, a field lamp joins the splat only once its view is known.</summary>
        static bool N4Withheld(int slot) => Night4 && Application.isPlaying && City.CityWorld.Active != null
                                            && (slot >= n4Known.Length || !n4Known[slot]);

        static void N4EnsureAtlas()
        {
            int rowsNeed = Mathf.Max(8, Mathf.NextPowerOfTwo((high + N4PerRow - 1) / N4PerRow));
            if (n4Atlas != null && n4Rows >= rowsNeed) return;
            int W = N4PerRow * N4Block;
            var old = n4Data; int oldRows = n4Rows;
            n4Rows = rowsNeed;
            n4Data = new ushort[W * n4Rows * 4];
            if (old != null) System.Array.Copy(old, n4Data, Mathf.Min(old.Length, n4Data.Length));
            else
            {
                ushort clear = Mathf.FloatToHalf(N4Clear), far = Mathf.FloatToHalf(99f);
                for (int i = 0; i < n4Data.Length; i += 4) { n4Data[i] = clear; n4Data[i + 1] = far; n4Data[i + 2] = clear; n4Data[i + 3] = far; }
            }
            if (old != null && oldRows < n4Rows)
            {
                ushort clear = Mathf.FloatToHalf(N4Clear), far = Mathf.FloatToHalf(99f);
                for (int i = old.Length; i < n4Data.Length; i += 4) { n4Data[i] = clear; n4Data[i + 1] = far; n4Data[i + 2] = clear; n4Data[i + 3] = far; }
            }
            if (n4Atlas != null) Object.Destroy(n4Atlas);
            n4Atlas = new Texture2D(W, n4Rows, TextureFormat.RGBAHalf, false, true)
            {
                name = "PSXLampVis", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave,
            };
            n4Dirty = true;
        }

        static void N4WriteRow(int slot)
        {
            int col = slot % N4PerRow, row = slot / N4PerRow;
            if (row >= n4Rows) return;
            int W = N4PerRow * N4Block;
            int baseT = (row * W + col * N4Block) * 4;
            for (int x = 0; x < N4Block; x++)
            {
                int b = x == 0 ? N4Bearings - 1 : x == N4Block - 1 ? 0 : x - 1;
                var v = n4Vis[slot * N4Bearings + b];
                int o = baseT + x * 4;
                n4Data[o] = Mathf.FloatToHalf(v.x); n4Data[o + 1] = Mathf.FloatToHalf(v.y);
                n4Data[o + 2] = Mathf.FloatToHalf(v.z); n4Data[o + 3] = Mathf.FloatToHalf(v.w);
            }
            n4Dirty = true;
        }

        static void N4Upload()
        {
            if (!n4Dirty || n4Atlas == null || N4Quiet) return;
            n4Atlas.SetPixelData(n4Data, 0);
            n4Atlas.Apply(false, false);
            n4Dirty = false;
        }

        /// <summary>Bind the atlas for the splat (N3Splat).</summary>
        static void N4BindSplat(Material m)
        {
            if (m == null) return;
            if (n4Atlas != null) m.SetTexture(LampVisId, n4Atlas);
        }

        /// <summary>Tools: the field lamp nearest p (plan) and its slot, or -1.</summary>
        public static int N4NearestSlot(Vector3 p, float maxM)
        {
            int best = -1; float bd = maxM * maxM;
            for (int i = 0; i < high; i++)
            {
                ref Entry e = ref entries[i];
                if (!e.used || !e.field || e.kind != Kind.Street) continue;
                float dx = e.pos.x - p.x, dz = e.pos.z - p.z, d2 = dx * dx + dz * dz;
                if (d2 < bd) { bd = d2; best = i; }
            }
            return best;
        }

        /// <summary>Tools: a slot's head, and its view on the bearing toward p (s1 e1 s2 e2), or false.</summary>
        public static bool N4ViewToward(int slot, Vector3 p, out Vector3 head, out Vector4 view)
        {
            head = default; view = new Vector4(N4Clear, 99f, N4Clear, 99f);
            if (slot < 0 || slot >= high || !entries[slot].used) return false;
            head = entries[slot].pos;
            if (slot >= n4Known.Length || !n4Known[slot]) return false;
            float a = Mathf.Atan2(p.z - head.z, p.x - head.x) / (Mathf.PI * 2f);
            if (a < 0f) a += 1f;
            int b = Mathf.Clamp(Mathf.FloorToInt(a * N4Bearings), 0, N4Bearings - 1);
            view = n4Vis[slot * N4Bearings + b];
            return true;
        }

        /// <summary>Tools: splat ONLY the field lamps within <paramref name="m"/> of <paramref name="p"/>
        /// (the leak probe's one lamp); NaN = every lamp.</summary>
        public static Vector3 N4SoloAt = new Vector3(float.NaN, 0f, 0f);
        public static float N4SoloM = 1f;
        static bool N4SoloSkips(Vector3 pos)
        {
            if (float.IsNaN(N4SoloAt.x)) return false;
            float dx = pos.x - N4SoloAt.x, dz = pos.z - N4SoloAt.z;
            return dx * dx + dz * dz > N4SoloM * N4SoloM;
        }
        /// <summary>Tools: the heads of the field street lamps within r (plan) of p.</summary>
        public static void FieldLampsNear(Vector3 p, float r, List<Vector3> heads)
        {
            heads.Clear();
            for (int i = 0; i < high; i++)
            {
                ref Entry e = ref entries[i];
                if (!e.used || !e.field || e.kind != Kind.Street || !e.on) continue;
                float dx = e.pos.x - p.x, dz = e.pos.z - p.z;
                if (dx * dx + dz * dz < r * r) heads.Add(e.pos);
            }
        }

        /// <summary>Tools: the static field's light on an upward surface at p (linear, the hue's
        /// units: the pool and glow with the vertical reach applied, as PSXLamps.cginc's w=3
        /// branch on the ground), read back from the GPU; -1 when there is no field.</summary>
        public static float N3LightAt(Vector3 p)
        {
            if (n3Tex == null || !n3Tex.IsCreated() || float.IsNaN(n3Origin.x)) return -1f;
            int x = Mathf.FloorToInt((p.x - n3Origin.x) / N3TexelM), z = Mathf.FloorToInt((p.z - n3Origin.y) / N3TexelM);
            if (x < 0 || z < 0 || x >= n3Res || z >= n3Res) return -1f;
            var req = UnityEngine.Rendering.AsyncGPUReadback.Request(n3Tex, 0, x, 1, z, 1, 0, 1, TextureFormat.RGBAFloat, null);
            req.WaitForCompletion();
            if (req.hasError) return -1f;
            var c = req.GetData<Color>()[0];
            float hY = n3BaseY + c.b / Mathf.Max(c.g, 1e-4f);
            float un = hY - p.y;
            float vP = Mathf.Clamp01((un + 1f) * 0.5f) * Mathf.Clamp01((16f - un) * 0.25f);
            float vG = Mathf.Clamp01((un + 8f) / 8f) * Mathf.Clamp01((16f - un) * 0.25f);
            return Mathf.Max(c.r, 0f) * vP + Mathf.Max(c.g, 0f) * vG;
        }

        /// <summary>Tools: force the field to be gathered and splatted again now.</summary>
        public static void N4Touch() => n3Version++;
        /// <summary>(night5) A switch flipped: gathered and splatted again on the next frame, past the half-second gate.</summary>
        public static void N4TouchNow() { n3Version++; n3ForceGather = true; n4Force = true; }
        static bool n3ForceGather;

        // ---- ONE NIGHT SKY ----
        // The owner's two clips: on I-77 black cloud shapes with hard edges against a navy sky
        // with stars; on West Trade a pale band along the horizon. Causes, measured off the
        // NIGHT 3 code: (1) a night cloud was lit by next to nothing - the moon's term and a
        // floor - while the clear sky behind it kept its scattered light, so every cloud was a
        // hole darker than the sky round it, its edge as hard as the puff's; (2) the lit city's
        // darkening of the sky (x0.25) was faded in over the first five degrees (saturate(dir.y
        // x 12)), so the low sky kept its old brightness: the pale band; (3) it was gated on the
        // lamp field being on (FieldActive), so it could switch; (4) the PHOTO sky (the game's
        // default) took no darkening at all. NIGHT 4: over the lit city at night the sky is ONE
        // gradient (near-black overhead, a little lighter low down), the source sky's clouds kept
        // only as a faint modulation of it (both skies), the stars over it, and the city's own low
        // warm glow (PSXSky.shader's CityGlow) the only bright thing in it; its weight eases over
        // two seconds and follows only the city being loaded and the hour.
        /// <summary>How much of the source sky's structure is replaced by the gradient (0..1).</summary>
        public static float N4SkyMix = 0.85f;
        /// <summary>The gradient (linear, the sky shader's own range): overhead and at the horizon.</summary>
        public static Color N4SkyZenith = new Color(0.0010f, 0.0012f, 0.0019f);
        public static Color N4SkyHorizon = new Color(0.0026f, 0.0026f, 0.0030f);
        /// <summary>Both gradient stops x this (the tools' variants: a float is what they can set).</summary>
        public static float N4SkyLevel = 1f;
        /// <summary>The city glow's share under NIGHT 4 (x CityFar's own).</summary>
        public static float N4GlowMul = 1f;
        /// <summary>The most a lamp-lit surface's effective albedo reads under NIGHT 4 (PSXLit: a pale
        /// pavement, plaza or face no brighter than lit asphalt), and the share of a face lit above
        /// its lamp's head (PSXLamps.cginc w=3).</summary>
        public static float N4AlbedoCap = 0.12f;
        /// <summary>(night5) The cap limits each lamp-lit surface's MEAN (its texture's last mip), not each
        /// texel: lane paint, crosswalks and stop bars stay brighter than the asphalt beside them and paving
        /// joints, kerb edges and grain keep their contrast (PC67: the per-texel cap flattened them all).
        /// PSX_N4_PAINT=0 = cdf3fc87's per-texel cap. Pushed as _PSXNight4.w 2 (1 = per texel).</summary>
        public static bool N4PaintKeep = System.Environment.GetEnvironmentVariable("PSX_N4_PAINT") != "0";
        /// <summary>(night5) No light past a solid's far side: the lamp field's and the car pools' 2 m texels
        /// are lit only as much as the least-lit corner of their footprint (a surface reads them bilinearly,
        /// so a lit texel at a shadow's edge spread up to 2 m into it), the per-pixel beam ends 0.5 m past
        /// the face its fan hit (it faded out 1.8 m past), and a car's reach that SHRINKS (a barrier or a
        /// wall cutting into the beam) follows within CarLights.OccShrinkS while one that grows still eases
        /// in over OccEaseS. PSX_N4_TIGHT=0 = cdf3fc87's edges.</summary>
        public static bool N4Tight = System.Environment.GetEnvironmentVariable("PSX_N4_TIGHT") != "0";
        static readonly int N4TightId = Shader.PropertyToID("_PSXN4Tight");
        static float n4CityW;
        static int n4SkyFrame = -1;
        static readonly int N4Id = Shader.PropertyToID("_PSXNight4");
        static readonly int N4ZenId = Shader.PropertyToID("_PSXN4SkyZen");
        static readonly int N4HorId = Shader.PropertyToID("_PSXN4SkyHor");

        /// <summary>_PSXNight4 (x the lit city's night sky weight, y the mix to the gradient, z the
        /// albedo cap, w on) and the gradient; once a frame the city weight eases to its target.</summary>
        static void PushNight4Globals(float night)
        {
            if (N4SafeNow && (OccOn || n4JobPending)) Night4PhysicsFence.Ensure();   // (its Update does the work: N4SafeTick)
            N4RestTick(night);
            Shader.SetGlobalFloat(N4TightId, OccOn && N4Tight && (!n4Rest || CarLights.AllOn) ? 1f : 0f);   // (a car's beams read it too)
            Shader.SetGlobalFloat(LightWallsId, LightWalls && !n4Rest ? 1f : 0f);
            if (LightWalls != n4SeenLW)
            {
                // the row flipped: the lamps' views are found again with their own grounds, the field splatted again
                n4SeenLW = LightWalls;
                if (n4Known.Length > 0) System.Array.Clear(n4Known, 0, n4Known.Length);
                for (int i = 0; i < lwGround.Length; i++) lwGround[i] = float.NaN;
                n4EyeKnown = false;
                N4TouchNow();
            }
            // (night5) any of NIGHT 4's switches changed (the LAB row, a tool's variant): the field is gathered and
            // splatted again (a lamp's view, the splat's edges) - a tool setting the static alone left it stale
            if (Night4 != n4SeenOn || N4Tight != n4SeenTight || N4Penumbra != n4SeenPen)
            {
                // switched on: every material not yet measured, at once (fix round: with N4Preload too - round 3 asked
                // for none, so a material made after the load kept the per-texel read, D6)
                if (Night4 && !n4SeenOn) n4MeanForce = true;
                n4SeenOn = Night4; n4SeenTight = N4Tight; n4SeenPen = N4Penumbra; N4TouchNow();
            }
            N4MeanTick();
            if (!Night4) { Shader.SetGlobalVector(N4Id, Vector4.zero); return; }
            if (Time.frameCount != n4SkyFrame)
            {
                n4SkyFrame = Time.frameCount;
                float target = Night3 && City.CityWorld.Active != null ? 1f : 0f;
                float dt = Application.isPlaying ? Mathf.Min(PictureClock.delta, 0.1f) : 1f;
                n4CityW = Mathf.MoveTowards(n4CityW, target, dt * 0.5f);
            }
            if (n4Rest) { Shader.SetGlobalVector(N4Id, Vector4.zero); return; }
            float w = n4CityW * Mathf.Clamp01(night);
            // w: 1 the per-texel cap, 2 night5's mean cap, 3 (round 3) with the facades' columns and the atlas cells
            Shader.SetGlobalVector(N4Id, new Vector4(w, N4SkyMix, N4AlbedoCap, N4PaintKeep ? (N4CellMeans ? 3f : 2f) : 1f));
            Shader.SetGlobalVector(N4ZenId, (Vector4)(N4SkyZenith * N4SkyLevel));
            Shader.SetGlobalVector(N4HorId, new Vector4(N4SkyHorizon.r * N4SkyLevel, N4SkyHorizon.g * N4SkyLevel, N4SkyHorizon.b * N4SkyLevel, N4GlowMul));
        }

        /// <summary>NIGHT 4's sky darkening weight for the dynamic sky (x N3SkyMul at a whole city night).</summary>
        static float N4SkyMulNow(float night) => Mathf.Lerp(1f, N3SkyMul, n4CityW * Mathf.Clamp01(night));
    }
}
