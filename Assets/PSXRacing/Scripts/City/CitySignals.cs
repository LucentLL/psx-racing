using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// CHARLOTTE'S JUNCTION FURNITURE, THE VISIBLE PART (plan WP-26 to WP-28):
    /// STOP signs and their stop bars at OSM's highway=stop, and traffic
    /// signals at highway=traffic_signals - mast arms uptown, span wires
    /// elsewhere (mast arms where a span will not string) - their heads facing
    /// every approach and cycling green, yellow, red in opposing pairs off ONE
    /// shared clock, glowing after dark like the street lamps. What traffic
    /// does at them (stopping, obeying the lights) is a later package: this
    /// only stands them up. <see cref="AspectOf"/> is the clock it will read.
    ///
    /// WHERE THE CONTROLS ARE. WP-10 resolved every tagged OSM node onto the
    /// raw ways and the export carries them (charlotte_city.bytes, section
    /// TAGN; <see cref="CityMap.tagged"/>): node, way, kind and (edge, s). A
    /// STOP's meaning at a junction node - stop=all, stop=minor,
    /// direction=forward|backward - comes from charlotte_stops.bytes
    /// (tools/city/stop_tags.mjs), keyed by node id.
    ///   * SIGNALS: a signal tagged at a junction node, or up to
    ///     <see cref="SignalSnapM"/> before one on its approach (a divided
    ///     road's are mapped on each carriageway), marks that node. Marked
    ///     nodes joined by an edge shorter than <see cref="ClusterM"/> are one
    ///     junction (a divided road's crossing is two to four graph nodes), and
    ///     a three-armed node just across one from a marked node joins it. Its
    ///     approaches are the edges that come INTO it from outside (a one-way
    ///     leaving it is none, a freeway mainline never). Opposing approaches
    ///     share a phase: the junction's main road (its biggest approach) and
    ///     whatever runs within 45 degrees of it are one pair, the rest the
    ///     other; half the junctions (a hash) start on the other pair.
    ///   * STOPS: at a junction node, stop=all stops every approach; a
    ///     direction stops that way's approach; otherwise the tagged way stops
    ///     if it is the node's minor road (two ways of one class: both stop,
    ///     which is the all-way stop the neighbourhoods are). A stop tagged on
    ///     an approach within <see cref="StopSnapM"/> of its junction stops that
    ///     approach. A signal wins over a stop at the same node.
    ///
    /// WHERE THEY STAND. Never in a lane, a driveway or a race run-off: a foot
    /// must be past the drawn pavement of EVERY road near it
    /// (<see cref="RoadsideOccupancy.RoadEdgeDistance"/>, the line model's
    /// edges - CityMap.Edge.PaveEdgeM's), on no building, lot or driveway,
    /// water, deck, lamp or sign cell of the roadside mask, and outside every
    /// city race route's run-off (<see cref="RaceRunOff"/>). The clear zone and
    /// the junction's sight triangles and corner spots are exactly where the
    /// mask keeps room for this furniture (RoadsideOccupancy's header), so they
    /// are allowed. A STOP sign stands on the approach's right at its stop
    /// line; a mast-arm pole at the approach's FAR-RIGHT corner - found by
    /// walking the line just outside its right edge on across the junction to
    /// the first clear spot past the node - with its arm out over the inbound
    /// lanes and a head over each (three at most); a span wire between the
    /// far-right corners of an opposing pair, a head hung where each inbound
    /// lane's line crosses it. Decided from global data (the static mask) plus
    /// the tile's own lamps, by the tile the junction's centre is in, which
    /// owns all of it; its feet are marked on the tile's mask before the
    /// poles, signs and trees take theirs.
    ///
    /// PHONES ARE THE BUDGET: a tile's junction furniture is THREE draws
    /// whatever it holds - one static mesh on the kit's signal atlas
    /// (<see cref="CityKit.signals"/>: tools/city/signals_atlas.py, the
    /// owner's pack metal and his Roads pack's STOP sign), one mesh of lenses
    /// on ONE runtime material shared by every tile, whose 4 x 2 texture the
    /// clock rewrites when a phase changes (the lenses ARE its texels), and
    /// one mesh of halos (PSX/Halo, NightGlow's) lit after dark, recoloured
    /// by vertex colour on a phase change. No per-light draw, no per-frame
    /// work between phase changes.
    /// </summary>
    public static partial class CitySignals
    {
        /// <summary>Tools switch the junction furniture off for an A/B.</summary>
        public static bool Enabled = true;

        // ==================================================================
        //  THE CLOCK
        // ==================================================================

        /// <summary>A phase: green, yellow, then an all-red clearance, for one
        /// pair of opposing approaches, then the same for the other.</summary>
        public const float GreenS = 14f, YellowS = 3.5f, AllRedS = 1.5f;
        public const float HalfCycleS = GreenS + YellowS + AllRedS;
        public const float CycleS = 2f * HalfCycleS;

        public enum Aspect : byte { Red = 0, Yellow = 1, Green = 2 }

        /// <summary>What a CHANNEL (a phase of a plan at an offset,
        /// CitySignals.Control) shows at clock time t (seconds). THE one
        /// clock: every head in the city and the traffic. Channels 0 and 1 are
        /// the old two-phase clock (a group number read as a channel).</summary>
        public static Aspect AspectOf(int channel, double t)
        {
            if (channel < 0 || channel >= chans.Count)
            {
                double w = t % CycleS;
                if (w < 0) w += CycleS;
                if (channel != 0) { w -= HalfCycleS; if (w < 0) w += CycleS; }
                return w < GreenS ? Aspect.Green : w < GreenS + YellowS ? Aspect.Yellow : Aspect.Red;
            }
            var c = chans[channel];
            double u = (t + c.offset - c.start) % c.cycle;
            if (u < 0) u += c.cycle;
            if (u < c.green) return Aspect.Green;
            if (u < c.green + c.yellow) return Aspect.Yellow;
            return Aspect.Red;
        }

        /// <summary>What an approach's head shows now.</summary>
        public static Aspect AspectNow(Approach a) => AspectOf(a.channel, Now);

        /// <summary>The clock's last time (<see cref="Tick"/>).</summary>
        public static double Now { get; private set; }

        static byte[] lastAspect = new byte[0];
        static bool[] changedNow = new bool[0];
        static bool lastNight, lampsDirty = true;

        /// <summary>
        /// Advance the one clock (CityWorld.Update; a tool calls it once after
        /// standing its tiles up). Rewrites the lens texture and the halos'
        /// colours only when a phase changes or night falls.
        /// </summary>
        public static void Tick(double t)
        {
            Now = t;
            int n = Mathf.Max(2, chans.Count);
            if (lastAspect.Length != n)
            {
                lastAspect = new byte[n]; changedNow = new bool[n];
                for (int i = 0; i < n; i++) lastAspect[i] = 255;
                lampsDirty = true;
            }
            bool any = false;
            for (int i = 0; i < n; i++)
            {
                byte s = (byte)AspectOf(i, t);
                if (s == lastAspect[i]) continue;
                lastAspect[i] = s; changedNow[i] = true; any = true;
            }
            bool night = NightGlow.On;
            bool nightFlip = night != lastNight;
            if (!any && !nightFlip && !lampsDirty) return;
            lastNight = night;
            WriteLamps();
            lampsDirty = false;
            // the halos: only the tiles that hold a channel that changed
            for (int i = halos.Count - 1; i >= 0; i--)
            {
                var h = halos[i];
                if (h.r == null || h.mesh == null) { halos.RemoveAt(i); continue; }
                h.r.enabled = night;
                if (!night) continue;
                bool touch = nightFlip || h.chans == null;
                if (!touch) foreach (int c in h.chans) if (c < n && changedNow[c]) { touch = true; break; }
                if (touch) Recolour(h);
            }
            if (any) System.Array.Clear(changedNow, 0, n);
        }

        // lens colours, lit and dark (sRGB). INCANDESCENT (the 1990s city,
        // 2026-10-29, the owner: "LEDs were not common"): a 1999 signal is a
        // filament behind a tinted lens - its red leans orange, its amber is a
        // yellower gold and its blue-green carries the filament's white; the
        // LED's saturated red, amber and mint (255,36,24 / 255,176,20 / 40,255,150)
        // were today's. The halo is softer and wider (HaloSizeM, _Strength).
        static readonly Color32[] LitColour = { new Color32(255, 62, 30, 255), new Color32(255, 186, 46, 255), new Color32(96, 236, 168, 255) };
        static readonly Color32[] DarkColour = { new Color32(46, 10, 8, 255), new Color32(44, 30, 6, 255), new Color32(6, 36, 24, 255) };
        static readonly Color32 Black = new Color32(0, 0, 0, 255);

        static bool Lit(int channel, int colour) =>
            (channel < lastAspect.Length && lastAspect[channel] != 255 ? lastAspect[channel] : (int)AspectOf(channel, Now)) == colour;

        static Texture2D lampTex;
        static Material lampMat, haloMat;
        static bool warned;

        static Color32[] lampPx;

        /// <summary>The lens texture's height: a row per channel, a power of two.</summary>
        static int LampRows => Mathf.NextPowerOfTwo(Mathf.Max(2, chans.Count));

        static void WriteLamps()
        {
            if (lampTex == null) return;
            int rows = lampTex.height, used = Mathf.Max(2, chans.Count);
            if (lampPx == null || lampPx.Length != rows * 4) lampPx = new Color32[rows * 4];
            for (int g = 0; g < rows; g++)
            {
                for (int c = 0; c < 3; c++) lampPx[g * 4 + c] = g < used && Lit(g, c) ? LitColour[c] : DarkColour[c];
                lampPx[g * 4 + 3] = Black;
            }
            lampTex.SetPixels32(lampPx);
            lampTex.Apply(false, false);
        }

        /// <summary>The kit's signal atlas material (null: the furniture is
        /// not drawn; the poles still stand).</summary>
        public static Material StaticMaterial()
        {
            var kit = CityKit.Get();
            return kit != null ? kit.signals : null;
        }

        /// <summary>
        /// THE LENSES' ONE MATERIAL: the kit's signal material without its
        /// atlas keyword, emissive (a lens is its own light, and at night an
        /// emitter the halation glows by), on a 4 x N texture - a column per
        /// lens colour, a row per CHANNEL (a plan's phase at an offset) - that
        /// <see cref="Tick"/> rewrites when a channel changes. Every lens in
        /// the city samples it.
        /// </summary>
        public static Material LampMaterial()
        {
            if (lampMat != null && lampTex != null && lampTex.height == LampRows) return lampMat;
            if (lampMat != null && lampTex != null)
            {
                // the plans changed (another map): the texture at the new height
                lampTex.Reinitialize(4, LampRows);
                lampPx = null;
                WriteLamps();
                return lampMat;
            }
            var baseMat = StaticMaterial();
            if (baseMat == null)
            {
                if (!warned) { warned = true; Debug.LogWarning("[City] the city kit has no signals material - the signal heads are not drawn (run a city build: PSXRacingBuilder.EnsureCityKit)."); }
                return null;
            }
            lampTex = new Texture2D(4, LampRows, TextureFormat.RGBA32, false)
            {
                name = "CitySignalLamps", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave,
            };
            lampMat = new Material(baseMat) { name = "CitySignalLamps", hideFlags = HideFlags.HideAndDontSave };
            lampMat.DisableKeyword("PSX_FURNITURE");
            lampMat.DisableKeyword("PSX_ATLAS_RECT");
            lampMat.mainTexture = lampTex;
            lampMat.mainTextureScale = Vector2.one;
            lampMat.mainTextureOffset = Vector2.zero;
            lampMat.color = Color.white;
            lampMat.SetFloat("_Emission", 1f);
            PSXTexDecode.Stamp(lampMat);
            lampsDirty = true;
            WriteLamps();
            return lampMat;
        }

        /// <summary>The halos' material: PSX/Halo (NightGlow's shader), white,
        /// each halo tinted by its vertex colour.</summary>
        public static Material HaloMaterial()
        {
            if (haloMat != null) return haloMat;
            var sh = Shader.Find("PSX/Halo");
            if (sh == null) return null;
            haloMat = new Material(sh) { name = "CitySignalHalos", hideFlags = HideFlags.HideAndDontSave };
            haloMat.SetColor("_Color", Color.white);
            haloMat.SetFloat("_Size", HaloSizeM);
            haloMat.SetFloat("_Strength", 1.05f);
            ApplyHaloCut();
            return haloMat;
        }

        /// <summary>Round J (J4, PSX_CITY_JFIX_HALOS, the LAB row "jhalos"): a lens's halo lit only toward the
        /// approach it faces (JunctionFix's cut), or the old cut.</summary>
        public static void ApplyHaloCut()
        {
            if (haloMat == null) return;
            haloMat.SetVector("_FaceCut", JunctionFix.HalosOn ? new Vector4(JunctionFix.HaloLo, JunctionFix.HaloHi, 0f, 0f)
                                                              : new Vector4(JunctionFix.HaloLoOld, JunctionFix.HaloHiOld, 0f, 0f));
        }

        /// <summary>A lens halo's half size (a street lamp's is 2.6 m): an
        /// incandescent lens's glow, wider and softer than the LED's 1.1.</summary>
        public const float HaloSizeM = 1.4f;

        sealed class HaloSet { public Mesh mesh; public Renderer r; public ushort[] lens; public int[] chans; public Color32[] cols; }
        static readonly List<HaloSet> halos = new List<HaloSet>();

        static void Recolour(HaloSet h)
        {
            for (int i = 0; i < h.lens.Length; i++)
            {
                int g = h.lens[i] >> 2, c = h.lens[i] & 3;   // the channel, the colour
                var col = Lit(g, c) ? LitColour[c] : Black;
                int v = i * 4;
                h.cols[v] = h.cols[v + 1] = h.cols[v + 2] = h.cols[v + 3] = col;
            }
            h.mesh.colors32 = h.cols;
        }

        // ==================================================================
        //  THE JUNCTIONS (decided once a map)
        // ==================================================================

        /// <summary>How far before a junction node a signal tagged on its
        /// approach still marks it.</summary>
        public const float SignalSnapM = 20f;
        /// <summary>Signal nodes joined by an edge this short are one junction.</summary>
        public const float ClusterM = 40f;
        /// <summary>(MEDIANS 145) How long a piece between two signal nodes may be for them to be one signal: on a street with a profile (six lanes and a railway in the middle, W.T. Harris at North Tryon: 41.6 m) a little more, else cars stop at a second line in the middle of the crossing.</summary>
        static float ClusterOf(CityMap.Edge e) => CityMeshes.PwHas(e.index) ? 48f : ClusterM;
        /// <summary>How far before a junction a stop tagged on its approach
        /// still stops that approach.</summary>
        public const float StopSnapM = 30f;
        /// <summary>The stop line: this far back from where the junction's
        /// patch starts.</summary>
        public const float StopBackM = 1.2f;

        // ---- crosswalks (roads pass L7, owner Q5 a) -------------------------
        /// <summary>A crosswalk starts this far out from the junction's patch,
        /// is this wide (10 ft), and its stop bar stands StopBackM (4 ft,
        /// MUTCD 3B.16) behind it: the bar's centre this far from the patch.</summary>
        public const float CrossInsetM = 0.3f, CrossWideM = 3.0f;
        public const float CrossStopBackM = CrossInsetM + CrossWideM + StopBackM + 0.5f * BarM;
        public static bool CrosswalksOn = System.Environment.GetEnvironmentVariable("PSX_CITY_CROSSWALKS") != "0";

        /// <summary>One crosswalk: the arm and the node it meets the junction
        /// at; the arc positions of its near and far edges and of the stop bar.</summary>
        public struct Crosswalk { public int edge, node, junction; public float sNear, sFar, sStop; public float k; public int twin; }   // (MEDIANS-1222) k: metres along per metre to the left of a->b; twin: the other half's key
        static List<Crosswalk> crosswalks;
        static Dictionary<long, int> crosswalkAt;
        public static int CrosswalkJunctions, CrosswalkArmsSkipped;

        /// <summary>Every crosswalk (tier-1 signalised junctions' arms).</summary>
        public static IReadOnlyList<Crosswalk> Crosswalks(CityMap map, CityMeshes.Trims trims) { Ensure(map, trims); return crosswalks; }

        /// <summary>The stop bar's distance from the patch on an arm with a
        /// crosswalk (0: none).</summary>
        /// <summary>Roads pass L8 (plan A13): how node n is controlled - 4 a
        /// signalised junction's member, 3 an all-way stop, 2 a stop on some
        /// approach, 0 nothing - and whether the approach of
        /// <paramref name="edgeA"/> or <paramref name="edgeB"/> into it stops.</summary>
        public static int ControlAt(CityMap map, CityMeshes.Trims trims, int n, int edgeA, int edgeB, out bool throughStops)
        {
            throughStops = false;
            Ensure(map, trims);
            if (junctions == null) return 0;
            if (nodeJunction == null)
            {
                nodeJunction = new Dictionary<int, Junction>(junctions.Count * 2);
                foreach (var jj in junctions) foreach (int m in jj.nodes) nodeJunction[m] = jj;
            }
            if (!nodeJunction.TryGetValue(n, out var j)) return 0;
            if (j.warrant) return 0;                                  // the paint answers to OSM's controls
            if (j.signal) return 4;
            if (j.allWay) return 3;
            bool any = false;
            foreach (var a in j.approaches)
            {
                if (a.ctl != 2) continue;
                any = true;
                if (a.node == n && (a.edge == edgeA || a.edge == edgeB)) throughStops = true;
            }
            return any ? 2 : 0;
        }
        static Dictionary<int, Junction> nodeJunction;

        public static float CrosswalkStopBack(CityMap map, CityMeshes.Trims trims, CityMap.Edge e, int node)
        {
            Ensure(map, trims);
            if (crosswalkAt == null || !crosswalkAt.TryGetValue(((long)e.index << 1) | (e.b == node ? 1L : 0L), out int ci)) return CityMeshes.CrossPlanOn ? CpBarBack(trims, e, node) : 0f;
            // DOT-2: a narrow (6 ft) crosswalk's bar stands nearer: this crosswalk's own
            if (!CityMeshes.DotMarksOn) return CrossStopBackM;   // (INTEG-2) off: the constant as before (the arc difference differs in the last bit: it moved paint and kerbs)
            var c = crosswalks[ci]; if (CityMeshes.CrossPlanOn) return Mathf.Max(0.6f, (e.a == node ? c.sStop : e.length - c.sStop) - trims.TrimAt(e, node));   // (from the arm's own mouth to the bar: the crosswalk need not stand right at that mouth; the arrows and ONLY follow it)
            return Mathf.Abs(c.sStop - c.sNear) + CrossInsetM;
        }

        /// <summary>Does this arm take a crosswalk: a street (not a freeway
        /// or a ramp, not in a tunnel), its own end at the junction (not
        /// clipped, not inside a cluster), with ribbon for the crosswalk and
        /// its stop bar?</summary>
        static bool CrosswalkFits(CityMap map, CityMeshes.Trims trims, CityMap.Edge e, int n)
        {
            if (e.a == e.b || e.tunnel || e.link || e.cls >= 5 || e.length < 6f) return false;
            if (trims.Internal(e.index) || trims.BranchAt(e, n) >= 0) return false;
            // only where the arm meets a junction's patch (a road mitred on
            // through a signal cluster's node has no mouth there)
            if (!trims.patch[n] || trims.TrimAt(e, n) < 0.5f) return false;
            float rib = e.length - trims.atA[e.index] - trims.atB[e.index];
            return rib >= CrossStopBackM + 2f;
        }

        /// <summary>One way into a junction: the edge, the node it arrives at,
        /// the stop line's arc position and plan point on the OSM line, the
        /// direction of travel, the inbound lanes' span right of that line
        /// (metres, + = right of travel) and count, the road's height there,
        /// and the phase group (signals).</summary>
        public struct Approach
        {
            public int edge, node;
            public float sStop;
            public Vector2 at, u;
            public float inL, inR;
            /// <summary>(ROADSALL) the plan's parking lane past inR at the stop line (0 with the lane plan off): poles and signs stand beyond it.</summary>
            public float extraR;
            /// <summary>Round J fix round (review D7): the bar's left end at the line set's nominal divider
            /// (e1fcf3d7's inL; = inL with PSX_CITY_JFIX_BARS off). The controller's crossing widths read it,
            /// so the phase timing does not move with the drawn-centre bar.</summary>
            public float inLNom;
            public int lanesIn;
            public float roadY;
            /// <summary>Signals: the junction's phase (0 = the main road's) and
            /// the clock's channel its heads show.</summary>
            public byte group;
            public ushort channel;
            /// <summary>STOP and yield junctions: 2 STOP, 1 YIELD (a give_way
            /// tag: no sign of ours, no bar - the road paint's yield line).</summary>
            public byte ctl;
            public Vector2 Right => new Vector2(u.y, -u.x);
        }

        public sealed class Junction
        {
            public int id;
            public bool signal, allWay;
            public Vector2 centre;
            public float roadY;
            public int[] nodes;
            public readonly List<Approach> approaches = new List<Approach>();
            public bool uptown;
            /// <summary>Decided by the MUTCD warrants where OSM says nothing
            /// (CitySignals.Control); the road paint ignores it.</summary>
            public bool warrant;
            /// <summary>Crosswalks on its arms (the plan walks them).</summary>
            public bool walks;
            /// <summary>Signals: the plan, its phases, the controller it runs
            /// in (its own id, or the junction it is linked to).</summary>
            public int plan = -1, controller = -1;
            public byte phases;
            /// <summary>Signals: no right turn on red (uptown's walked
            /// junctions, where the city posts NO TURN ON RED).</summary>
            public bool NoTurnOnRed => signal && uptown && walks;
            /// <summary>Only yields (give_way tags): no STOP here.</summary>
            public bool YieldOnly { get { foreach (var a in approaches) if (a.ctl != 1) return false; return !signal && approaches.Count > 0; } }
        }

        static CityMap mapFor;
        static CityMeshes.Trims trimsFor;
        static List<Junction> junctions;
        static Dictionary<long, List<Junction>> byTile;

        /// <summary>Every junction with furniture (the tools' census).</summary>
        public static IReadOnlyList<Junction> All(CityMap map, CityMeshes.Trims trims) { Ensure(map, trims); return junctions; }

        /// <summary>Has this tile a junction to furnish?</summary>
        public static bool AnyIn(CityMap map, CityMeshes.Trims trims, int tx, int tz)
        {
            if (map == null || trims == null) return false;
            Ensure(map, trims);
            return byTile.ContainsKey(Key(tx, tz));
        }

        static long Key(int tx, int tz) => ((long)tx << 24) ^ (tz & 0xFFFFFF);

        /// <summary>Every tile that owns a junction (the census), in a fixed order.</summary>
        public static List<Vector2Int> Tiles(CityMap map, CityMeshes.Trims trims)
        {
            Ensure(map, trims);
            var l = new List<Vector2Int>(byTile.Count);
            foreach (var kv in byTile)
            {
                var j = kv.Value[0];
                l.Add(new Vector2Int(Mathf.FloorToInt(j.centre.x / CityMeshes.TileSize), Mathf.FloorToInt(j.centre.y / CityMeshes.TileSize)));
            }
            l.Sort((a, b) => a.y != b.y ? a.y.CompareTo(b.y) : a.x.CompareTo(b.x));
            return l;
        }

        /// <summary>charlotte_stops.bytes: stop=all 1, forward 2, backward 4, minor 8.</summary>
        static Dictionary<ulong, byte> LoadStopFlags()
        {
            var d = new Dictionary<ulong, byte>();
            var ta = Resources.Load<TextAsset>("charlotte_stops");
            if (ta == null) { Debug.LogWarning("[City] Resources/charlotte_stops.bytes missing (node tools/city/stop_tags.mjs) - stops are read from the graph alone."); return d; }
            var b = ta.bytes;
            if (b.Length < 12 || b[0] != 'P' || b[1] != 'S' || b[2] != 'T' || b[3] != 'P') { Debug.LogError("[City] charlotte_stops.bytes: bad magic"); return d; }
            int n = System.BitConverter.ToInt32(b, 8);
            for (int i = 0; i < n && 12 + i * 9 + 9 <= b.Length; i++)
            {
                int p = 12 + i * 9;
                ulong id = System.BitConverter.ToUInt32(b, p) | ((ulong)System.BitConverter.ToUInt32(b, p + 4) << 32);
                d[id] = b[p + 8];
            }
            Resources.UnloadAsset(ta);
            return d;
        }

        static int Degree(CityMap map, int n)
        {
            int k = 0;
            foreach (int ei in map.nodeEdges[n]) { var e = map.edges[ei]; if (e.a != e.b) k++; }
            return k;
        }

        static void Ensure(CityMap map, CityMeshes.Trims trims)
        {
            // (REVIEW136 12-21) THE CONTROL TRIMS, whoever asks (Trims.control: the ones signals and stop lines keep). The tile build asked with its
            // SURFACE trims (the median noses, the minor junctions), the marks, the trees and the traffic with the rule's: the whole city's
            // table was worked out again each time the two took turns (0.35 s; 1,510 times in the first 8,500 tiles of PC136's bake), and what
            // reads the table without asking first (DotCrosswalkReach) got whichever of the two was left standing.
            if (trims != null && trims.control != null) trims = trims.control;
            if (mapFor == map && trimsFor == trims && junctions != null) return;
            mapFor = map; trimsFor = trims;
            nodeJunction = null;
            junctions = new List<Junction>();
            byTile = new Dictionary<long, List<Junction>>();
            crosswalks = new List<Crosswalk>();
            crosswalkAt = new Dictionary<long, int>(); cpBar.Clear(); cpInside.Clear(); cpSig.Clear(); ScClear(); crosswalkSlip.Clear();
            CrosswalkJunctions = 0; CrosswalkArmsSkipped = 0; Cp = default; CpLog.Clear();
            Counts = default;
            MitreReset();
            ResetPlans();
            if (map == null || map.tagged == null) return;
            int nn = map.nodes.Length;

            // ---- signals: the nodes they mark
            // (round 2, CitySignals.Signals2: by each tag's own way and direction;
            // PSX_CITY_SIGNALS2=0: the nearer end of the tag's edge, as it was)
            var sig = new bool[nn];
            bool[] lineEdge = null, fresh = null, touched = null;
            float[] stubLen = null, lineBack = null;
            var blinkers = new List<int>();
            if (Signals2On)
            {
                lineEdge = new bool[map.edges.Length]; lineBack = new float[map.edges.Length * 2]; fresh = new bool[nn]; touched = new bool[nn]; stubLen = new float[nn];
                MarkSignals2(map, sig, lineEdge, lineBack, blinkers, fresh);
            }
            else { sigTagsFor = null; S2 = default; Sig2Refused.Clear(); Sig2Special.Clear(); MarkSignalsOld(map, sig); }

            // ---- one junction per cluster of marked nodes
            var parent = new int[nn];
            for (int i = 0; i < nn; i++) parent[i] = i;
            int Find(int x) { while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; } return x; }
            void Union(int a, int b) { a = Find(a); b = Find(b); if (a != b) parent[System.Math.Max(a, b)] = System.Math.Min(a, b); }
            var member = new bool[nn];
            for (int i = 0; i < nn; i++)
            {
                if (!sig[i]) continue;
                member[i] = true;
                if (Signals2On && fresh[i]) touched[i] = true;
                foreach (int ei in map.nodeEdges[i])
                {
                    var e = map.edges[ei];
                    if (e.a == e.b || e.length > ClusterOf(e)) continue;
                    int o = e.a == i ? e.b : e.a;
                    if (sig[o]) Union(i, o);
                    else if (e.length <= 30f && Degree(map, o) >= 3 && !(e.cls >= 5 && !e.link))
                    {
                        // round 2: the stop line stands ON this edge (its own tag): the node behind it stays outside
                        if (Signals2On && lineEdge[ei] && ApproachWhyNot(map, trims, e, i).Length == 0) { S2.joinsHeld++; continue; }
                        member[o] = true; Union(i, o);
                    }
                    else if (Signals2On && Degree(map, o) == 2)
                    {
                        // round 2: marked nodes joined through joints (a way split a few metres out) are one junction
                        float len = e.length; int at = o, via = ei;
                        chainScratch.Clear(); chainScratch.Add(o);
                        for (int hop = 0; hop < 6 && len <= ClusterM; hop++)
                        {
                            int next = -1;
                            foreach (int oi in map.nodeEdges[at]) { var x = map.edges[oi]; if (oi != via && x.a != x.b) next = oi; }
                            if (next < 0) break;
                            var ne = map.edges[next];
                            len += ne.length; via = next;
                            at = ne.a == at ? ne.b : ne.a;
                            if (Degree(map, at) != 2) break;
                            chainScratch.Add(at);
                        }
                        if (len <= ClusterM && at != i && sig[at] && Degree(map, at) >= 3)
                        {
                            foreach (int m in chainScratch) { member[m] = true; touched[m] = true; Union(i, m); }
                            Union(i, at); S2.chainJoins++;
                        }
                    }
                }
            }
            MapCtlPairs(map, Union);   // DOT-3 (PSX_CITY_MAPCTL=1): a divided road's two mid-block signal nodes are one signal
            var clusters = new Dictionary<int, List<int>>();
            for (int i = 0; i < nn; i++)
            {
                if (!member[i]) continue;
                int r = Find(i);
                if (!clusters.TryGetValue(r, out var l)) clusters[r] = l = new List<int>(4);
                l.Add(i);
            }
            var inCluster = new int[nn];
            for (int i = 0; i < nn; i++) inCluster[i] = -1;
            foreach (var kv in clusters) foreach (int n in kv.Value) inCluster[n] = kv.Key;

            var keys = new List<int>(clusters.Keys);
            keys.Sort();
            foreach (int root in keys)
            {
                if (BuildCluster(clusters[root], root, false)) { Counts.osmSignals++; continue; }
                if (!Signals2On) continue;
                // round 2: a cluster that stands no signal gives its nodes back to the STOP tags and the warrants
                foreach (int n in clusters[root]) { inCluster[n] = -1; sig[n] = false; member[n] = false; S2.released++; }
            }

            // one signalised junction per cluster: its approaches, its crosswalks
            // (OSM's only: a warrant's leaves the road paint as it was)
            bool BuildCluster(List<int> ns, int root, bool warrant)
            {
                bool round2 = Signals2On && !warrant, isNew = false;
                if (round2)
                {
                    // an arm too short for its stop line whose far end is a joint: the joint comes in,
                    // and the line stands on the road behind it (Five Points: 4-6 m stubs)
                    for (int k = 0; k < ns.Count && ns.Count < 48; k++)
                    {
                        int n = ns[k];
                        if (touched[n]) isNew = true;
                        // the whole paved junction of each node (a junction cluster of the meshes: the
                        // edges inside it have no ribbon to stand a line on) is the signal's
                        var jc = trims.ClusterOfNode(n);
                        if (jc != null)
                            foreach (int m in jc.nodes)
                                if (inCluster[m] < 0) { inCluster[m] = root; touched[m] = true; ns.Add(m); S2.meshNodesIn++; }
                        foreach (int ei in map.nodeEdges[n])
                        {
                            var e = map.edges[ei];
                            if (e.a == e.b) continue;
                            int o = e.a == n ? e.b : e.a;
                            if (inCluster[o] >= 0 || Degree(map, o) != 2) continue;
                            if (CityMeshes.CrossPlanOn && CityMeshes.DotMarksOn && stubLen[n] + e.length <= StubReachM && CpBehind(map, e, o)) { inCluster[o] = root; stubLen[o] = stubLen[n] + e.length; touched[o] = true; ns.Add(o); cpInside.Add(ei); Cp.stubs++; isNew = true; continue; }   // (MEDIANS-1222) the photo has the crosswalk behind that joint: the arm begins there
                            if (e.oneway && e.a == n) continue;                      // it leaves: no line to stand
                            if (stubLen[n] + e.length > StubReachM || !ArmTooShort(trims, e, n)) continue;
                            inCluster[o] = root; stubLen[o] = stubLen[n] + e.length; touched[o] = true;
                            ns.Add(o); S2.stubsIn++; isNew = true;
                        }
                    }
                    // no new signal without a crossing: two roads at least
                    if (isNew && RoadsAt(map, ns, inCluster, root) < 2 && !HasMid(ns))   // DOT-3: a mid-block signal crosses what the game does not draw
                    {
                        S2.refusedNoCross++;
                        if (Sig2Refused.Count < 400) Sig2Refused.Add($"n{root} ({map.nodes[root].x:0},{map.nodes[root].y:0}) [{NamesAt(map, ns)}] {ns.Count} nodes: one road, no crossing in the game");
                        return false;
                    }
                }
                if (warrant && CpPhotoWalks(map, ns, inCluster, root)) { warrant = false; Sc.guessed++; }   // (LANES-144) the photo has a crosswalk at this signal of the rule's: it is a real one, its records count
                var j = new Junction { signal = true, nodes = ns.ToArray(), warrant = warrant };
                int arms = 0;
                // roads pass L7 (Q5 a): a tier-1 signalised junction (its best
                // arm tier 1) has a crosswalk on every arm that takes one
                int tier = 3;
                foreach (int n in ns)
                    foreach (int ei in map.nodeEdges[n])
                    {
                        var e = map.edges[ei];
                        if (e.a == e.b || inCluster[e.a == n ? e.b : e.a] == root) continue;
                        tier = Mathf.Min(tier, CityTier.Of(e));
                    }
                bool walks = DotWalks(warrant, tier);   // DOT-1: every signal (PSX_CITY_DOTMARKS=1), else tier-1 OSM signals
                scOld = ScNamed(map, ns, scOldAt); cwPending.Clear(); if (CityMeshes.CrossPlanOn && CityMeshes.DotMarksOn) CpDecide(map, trims, ns, inCluster, root, warrant, tier, walks);
                int skipped = 0;
                foreach (int n in ns)
                    foreach (int ei in map.nodeEdges[n])
                    {
                        var e = map.edges[ei];
                        if (e.a == e.b) continue;
                        int o = e.a == n ? e.b : e.a;
                        long ck = ((long)ei << 1) | (e.a == n ? 0L : 1L); bool inner = cpIn.Count > 0 && cpIn.Contains(ck); if (inCluster[o] == root && !inner && !CpLoop(e)) continue;   // (inner: its crosswalk stands on the piece before a slip lane's joint)
                        if (!inner) arms++; if (CpMerges(map, e, n)) { if (!warrant && ScSignalSlip(map, trims, e, n, out float slipBack) && MakeApproach(map, trims, e, n, out var aps, slipBack)) { j.approaches.Add(aps); cpBar[((long)ei << 1) | 1L] = slipBack; Sc.slipSignals++; ScSay($"n{n} slip e{ei}: keeps its signal, stop line {slipBack:0.0} m back, behind its own crosswalk"); } continue; }   // (MEDIANS-1222) a slip lane that runs into the street beside it has no stop bar and no signal
                        // (INTEG-2) the arm's walk is asked at the crosswalk itself too (its near and far edge), and the tier-1
                        // rule does not lay one whose end the walk plan took the walk from (both only with SURVEYWALKS and DOTMARKS on)
                        float m0 = e.a == n ? trims.atA[e.index] : e.length - trims.atB[e.index], d0 = e.a == n ? 1f : -1f;
                        float cwN = m0 + d0 * CrossInsetM, cwF = m0 + d0 * (CrossInsetM + CrossWideM);
                        bool armOk = DotArmWalks(map, e, n, cwN, cwF) || (!warrant && tier == CityTier.T1 && !DotArmLostWalk(map, e, cwN, cwF));
                        bool cw = walks && CrosswalkFits(map, trims, e, n) && armOk;
                        if (!cw && MapCtlOn && round2 && HasMid(ns) && !CpMidSeen(map, ns) && MidCrosswalkArm(map, ns, n, e)) { cw = true; MC.midCrosswalks++; }   // DOT-3: a mid-block signal's crosswalk where both sides have a walk
                        // DOT-2: an arm too short for the 10 ft crosswalk takes the 6 ft one (MUTCD 3B.18 minimum)
                        float cwWide = CrossWideM;
                        if (!cw && walks && armOk && DotNarrowFits(map, trims, e, n)) { cw = true; cwWide = DotNarrowWideM; Dot.narrowCrosswalks++; }
                        // (MEDIANS-1222) one line from kerb to kerb, both halves of a divided road together, where the photo has it
                        CpWalk cpw = default; bool cp = CityMeshes.CrossPlanOn && CityMeshes.DotMarksOn && !(MapCtlOn && round2 && HasMid(ns) && !CpMidSeen(map, ns)) && cpOv.TryGetValue(((long)e.index << 1) | (e.a == n ? 0L : 1L), out cpw); if (cp) { cw = cpw.has; cwWide = cpw.has ? cpw.depth : cwWide; }
                        if (walks && !cw && !e.link && e.cls < 5) skipped++;
                        float cwBack = CityMeshes.DotMarksOn ? CrossInsetM + cwWide + StopBackM + 0.5f * BarM : CrossStopBackM;   // (INTEG-2) off: the constant as before, bit for bit
                        if (cw)
                        {
                            bool atA = e.a == n;
                            float mouth = atA ? trims.atA[e.index] : e.length - trims.atB[e.index], dir = atA ? 1f : -1f;
                            if (cp)
                            {
                                LineModel.Extents(e, atA ? cpw.d0 : e.length - cpw.d0, out float em, out float ep); float lean = Mathf.Abs(cpw.k) * Mathf.Max(em, ep), stop = cpw.d0 + cwWide + lean + StopBackM + 0.5f * BarM; cwBack = stop - trims.TrimAt(e, n);
                                cwPending.Add(new Crosswalk { edge = e.index, node = n, sNear = atA ? cpw.d0 : e.length - cpw.d0, sFar = atA ? cpw.d0 + cwWide : e.length - cpw.d0 - cwWide, sStop = atA ? stop : e.length - stop, k = -cpw.k, twin = cpw.twin });
                            }
                            else cwPending.Add(new Crosswalk { edge = e.index, node = n, sNear = mouth + dir * CrossInsetM,
                                                         sFar = mouth + dir * (CrossInsetM + cwWide), sStop = mouth + dir * cwBack });
                        }
                        if (cpOut.Count > 0 && cpOut.Contains(ck)) continue;
                        float stopBack = cw ? cwBack : StopBackM; if (!cw && !warrant && OneMouthOn && CityMeshes.CrossPlanOn && CityMeshes.DotMarksOn && !CityMeshes.CpPatched(map, n) && !CityMeshes.MpArmMeet(e, n, out _) && ScClearAt(map, trims, e, n, out float clearM)) { float mth = trims.TrimAt(e, n); stopBack = ScBarOutM(mth, clearM) + clearM - mth; if (ScBlind) ScBarAt(map, e, n, trims.TrimAt(e, n), stopBack); }
                        if (!cw && !warrant && !ScLinkBar(map, trims, e, n, ref stopBack)) continue;   // (LANES-144) no stop line between the crosswalks
                        if (!cw && !warrant && CpPhotoBar(map, trims, e, n, out float photoBack) && MakeApproach(map, trims, e, n, out var apb, photoBack)) { j.approaches.Add(apb); cpBar[((long)ei << 1) | (e.b == n ? 1L : 0L)] = photoBack; continue; }   // (MEDIANS-1222)
                        if (round2 && !cw)
                        {
                            // round 2: the stop line where its own tag stands (a mapper puts a directed
                            // signal AT the stop line: 15-40 m back at a wide junction or where a ramp
                            // joins), never nearer than the junction's own line; at a junction with a
                            // fan no more than 15 m behind it (the game's box is the smaller one), at a
                            // mitred node (a ramp joining a carriageway: no mouth of its own) the tag's own place
                            float lb = lineBack[(ei << 1) | (e.b == n ? 1 : 0)];
                            float tagBack = lb > 0f ? Mathf.Min(lb, SignalReachM) - trims.TrimAt(e, n) : 0f;
                            if (trims.patch[n]) tagBack = Mathf.Min(tagBack, stopBack + 15f);
                            if (tagBack > stopBack && MakeApproach(map, trims, e, n, out var at, tagBack)) { j.approaches.Add(at); S2.linesAtTag++; if (CityMeshes.CrossPlanOn) cpBar[((long)ei << 1) | (e.b == n ? 1L : 0L)] = tagBack; continue; }
                        }
                        if (MakeApproach(map, trims, e, n, out var a, stopBack)) j.approaches.Add(a);
                    }
                scOld = false;
                // DOT-3 (PSX_CITY_MAPCTL=1): a mid-block signal has the road's own arms (two a node) and one approach a direction
                bool mid = round2 && HasMid(ns);
                if (mid && arms >= 2 && j.approaches.Count >= 1 && j.approaches.Count >= MidArriving(map, ns, inCluster, root)) { if (j.approaches.Count == 1) MC.midOneWay++; }
                else if (mid || arms < 3 || j.approaches.Count < 2)
                {
                    if (mid) { MC.midRefused++; if (MapCtlLog.Count < 400) MapCtlLog.Add($"n{root} ({map.nodes[root].x:0},{map.nodes[root].y:0}) [{NamesAt(map, ns)}]: {arms} arms, {j.approaches.Count} approaches:{ArmsWhyNot(map, trims, ns, inCluster, root)}"); }
                    if (round2)
                    {
                        S2.refusedArms++;
                        if (Sig2Refused.Count < 400) Sig2Refused.Add($"n{root} ({map.nodes[root].x:0},{map.nodes[root].y:0}) [{NamesAt(map, ns)}] {ns.Count} nodes: {arms} arms, {j.approaches.Count} approaches that can stand a stop line:{ArmsWhyNot(map, trims, ns, inCluster, root)}");
                    }
                    return false;
                }
                for (int i = 0; i < j.approaches.Count; i++) { var ap = j.approaches[i]; ap.ctl = 4; j.approaches[i] = ap; }
                Finish(map, j, root);
                if (CityMeshes.CrossPlanOn && !warrant) foreach (int m in ns) cpSig[m] = root;
                j.walks = cwPending.Count > 0;
                if (cwPending.Count > 0) CrosswalkJunctions++;
                CrosswalkArmsSkipped += skipped;
                foreach (var c in cwPending)
                {
                    var cc = c; cc.junction = j.id;
                    var ce = map.edges[c.edge];
                    crosswalkAt[((long)c.edge << 1) | (ce.b == c.node ? 1L : 0L)] = crosswalks.Count;
                    crosswalks.Add(cc);
                }
                return true;
            }

            // ---- stops
            var flags = LoadStopFlags();
            var stopAt = new Dictionary<int, Junction>();
            var seen = new HashSet<long>();
            void AddStop(int n, CityMap.Edge e, bool allWay, byte ctl = 2, bool warrant = false, int atNode = -1, float stopBack = StopBackM)
            {
                if (inCluster[n] >= 0 || sig[n]) return;              // a signal wins
                int at = n;
                // control round (CitySignals.Mitre): the line of an arm clipped onto its host at a mitred
                // node stands where its bar is clear of the host - the warrant's own (atNode given), or
                // an OSM tag's there (PSX_CITY_MITREWARRANT=0: as before)
                if (atNode < 0 && MitreTagLine(map, trims, e, n, out int mle, out int mln, out float mback))
                { e = map.edges[mle]; atNode = mln; stopBack = mback; }
                if (atNode >= 0) at = atNode;
                else if (Signals2On)
                {
                    // round 2: an arm too short for its line whose far end is a joint stands the line behind the joint
                    float len = 0f;
                    for (int hop = 0; hop < 3; hop++)
                    {
                        if ((e.oneway && e.a == at) || !ArmTooShort(trims, e, at)) break;
                        int far = e.a == at ? e.b : e.a;
                        if (Degree(map, far) != 2 || inCluster[far] >= 0 || len + e.length > StubReachM) break;
                        int next = -1;
                        foreach (int oi in map.nodeEdges[far]) { var x = map.edges[oi]; if (oi != e.index && x.a != x.b) next = oi; }
                        if (next < 0) break;
                        len += e.length; e = map.edges[next]; at = far;
                    }
                }
                if (!seen.Add(((long)e.index << 1) | (e.b == at ? 1L : 0L))) return;
                if (!MakeApproach(map, trims, e, at, out var a, stopBack)) return;
                if (OneMouthOn && CityMeshes.CrossPlanOn && stopBack > StopBackM + 0.5f) cpBar[((long)e.index << 1) | (e.b == at ? 1L : 0L)] = stopBack;   // (LANES-144) the turn arrows stay behind a stop sign's line too (Idlewild Road)
                a.ctl = ctl;
                if (!stopAt.TryGetValue(n, out var j)) stopAt[n] = j = new Junction { signal = false, nodes = new[] { n }, warrant = warrant };
                if (at != n && System.Array.IndexOf(j.nodes, at) < 0)
                {
                    var grown = new int[j.nodes.Length + 1];
                    j.nodes.CopyTo(grown, 0); grown[j.nodes.Length] = at;
                    j.nodes = grown; S2.stopStubs++;
                }
                j.approaches.Add(a);
                j.allWay |= allWay;
            }
            // round 2: a flashing beacon's junction is an all-way STOP
            if (Signals2On)
                foreach (int n in blinkers)
                {
                    if (sig[n] || inCluster[n] >= 0) continue;
                    foreach (int ei in map.nodeEdges[n]) AddStop(n, map.edges[ei], true);
                    S2.blinkerAllWay++;
                }
            foreach (var t in map.tagged)
            {
                if (t.kind != 2 || t.edge < 0 || t.edge >= map.edges.Length) continue;
                var e = map.edges[t.edge];
                flags.TryGetValue(t.nodeId, out byte f);
                bool fwd = (f & 2) != 0, back = (f & 4) != 0;
                float d0 = t.s, d1 = e.length - t.s;
                if (Signals2On && !(Mathf.Min(d0, d1) < 1.5f && Degree(map, d0 <= d1 ? e.a : e.b) >= 3))
                {
                    // round 2: on an approach (or on a joint): the junction its traffic drives into, along its own way
                    if (!WalkTag(map, t.edge, t.s, fwd ? 1 : back ? -1 : e.oneway ? 1 : 0, out int n, out int arrive)) continue;
                    if (arrive != t.edge || Mathf.Min(d0, d1) > StopSnapM) S2.stopRowsWalked++;
                    if ((f & 1) != 0)
                    {
                        // stop=all on an approach: every approach of its junction stops
                        S2.stopAllWayByRow++;
                        foreach (int ei in map.nodeEdges[n]) AddStop(n, map.edges[ei], true);
                    }
                    else AddStop(n, map.edges[arrive], false);
                    continue;
                }
                if (Mathf.Min(d0, d1) < 1.5f)
                {
                    // AT a junction node
                    int n = d0 <= d1 ? e.a : e.b;
                    if (Degree(map, n) < 3) continue;
                    if (Signals2On && (f & 8) != 0 && (f & 1) == 0 && !fwd && !back)
                    {
                        // round 2: stop=minor on a junction node: the node's minor road by its THROUGH road -
                        // the stem of a T stops, never the street that carries on (two streets of one class
                        // were both stopped). A plain STOP on a junction node stays as it was: OSM's own
                        // convention for it is the all-way stop.
                        ThroughArms(map, n, out int t1, out int t2);
                        if (t1 >= 0 && t2 >= 0)
                        {
                            foreach (int ei in map.nodeEdges[n])
                            {
                                var o = map.edges[ei];
                                if (o.wayId != t.wayId) continue;
                                if (ei == t1 || ei == t2) { S2.stopThroughKept++; continue; }
                                AddStop(n, o, false);
                            }
                            continue;
                        }
                    }
                    if ((f & 1) != 0)
                    {
                        foreach (int ei in map.nodeEdges[n]) AddStop(n, map.edges[ei], true);
                        continue;
                    }
                    if (fwd || back)
                    {
                        // along the way's own direction (the edges keep its order)
                        foreach (int ei in map.nodeEdges[n])
                        {
                            var o = map.edges[ei];
                            if (o.wayId != t.wayId) continue;
                            if ((fwd && o.b == n) || (back && o.a == n)) AddStop(n, o, false);
                        }
                        continue;
                    }
                    // the node's minor road stops (two of one class: both do)
                    int minCls = int.MaxValue, wayCls = int.MaxValue;
                    foreach (int ei in map.nodeEdges[n])
                    {
                        var o = map.edges[ei];
                        minCls = Mathf.Min(minCls, o.cls);
                        if (o.wayId == t.wayId) wayCls = Mathf.Min(wayCls, o.cls);
                    }
                    if (wayCls > minCls) continue;
                    foreach (int ei in map.nodeEdges[n])
                    {
                        var o = map.edges[ei];
                        if (o.wayId == t.wayId) AddStop(n, o, false);
                    }
                }
                else if (Mathf.Min(d0, d1) <= StopSnapM)
                {
                    // on an approach, just before its junction
                    int n = d0 <= d1 ? e.a : e.b;
                    if (Degree(map, n) < 3) continue;
                    if (fwd && n != e.b) continue;
                    if (back && n != e.a) continue;
                    AddStop(n, e, false);
                }
            }
            // ---- yields (highway=give_way): the tagged way's approach that is
            // not the node's through road, or the approach it stands on
            foreach (var t in map.tagged)
            {
                if (t.kind != 1 || t.edge < 0 || t.edge >= map.edges.Length) continue;
                var e = map.edges[t.edge];
                float d0 = t.s, d1 = e.length - t.s;
                if (Signals2On && !(Mathf.Min(d0, d1) < 1.5f && Degree(map, d0 <= d1 ? e.a : e.b) >= 3))
                {
                    // round 2: on an approach: the junction its traffic drives into, along its own way
                    byte yf = 0;
                    if (sigTagsFor != null) sigTagsFor.TryGetValue(t.nodeId, out yf);
                    int yd = (yf & 3) == 1 ? 1 : (yf & 3) == 2 ? -1 : e.oneway ? 1 : 0;
                    if (!WalkTag(map, t.edge, t.s, yd, out int yn, out int ya)) continue;
                    if (ya != t.edge || Mathf.Min(d0, d1) > StopSnapM) S2.yieldRowsWalked++;
                    AddStop(yn, map.edges[ya], false, 1);
                    continue;
                }
                int n = d0 <= d1 ? e.a : e.b;
                if (Degree(map, n) < 3) continue;
                if (Mathf.Min(d0, d1) < 1.5f)
                {
                    ThroughArms(map, n, out int t1, out int t2);
                    foreach (int ei in map.nodeEdges[n])
                    {
                        var o = map.edges[ei];
                        if (o.wayId != t.wayId || ei == t1 || ei == t2) continue;
                        if (o.oneway && o.a == n) continue;
                        AddStop(n, o, false, 1);
                    }
                }
                else if (Mathf.Min(d0, d1) <= StopSnapM)
                {
                    if (e.oneway && e.a == n) continue;
                    AddStop(n, e, false, 1);
                }
            }

            // ---- THE WARRANTS where OSM says nothing (CitySignals.Control)
            if (WarrantsOn)
            {
                var taken = new bool[nn];
                var sigMember = new bool[nn];
                for (int i = 0; i < nn; i++) { sigMember[i] = member[i] || sig[i]; taken[i] = sigMember[i]; }
                foreach (var kv in stopAt) taken[kv.Key] = true;
                var wsig = new bool[nn];
                foreach (var d in Warrants(map, trims, taken, sigMember))
                {
                    if (d.signal) { wsig[d.node] = true; Counts.warrantSignalNodes++; continue; }
                    if (d.mitre != null)
                    {
                        // control round: a mitred node's side streets, each with its own line and control
                        foreach (var ma in d.mitre) AddStop(d.node, map.edges[ma.edge], false, ma.ctl, true, ma.at, ma.back);
                        continue;
                    }
                    foreach (int ei in d.stops) AddStop(d.node, map.edges[ei], d.allWay, 2, true);
                }
                // the warrants' signals: one junction per cluster, as OSM's
                for (int i = 0; i < nn; i++)
                {
                    if (!wsig[i]) continue;
                    foreach (int ei in map.nodeEdges[i])
                    {
                        var e = map.edges[ei];
                        if (e.a == e.b || e.length > ClusterOf(e)) continue;
                        int o = e.a == i ? e.b : e.a;
                        if (wsig[o]) Union(i, o);
                    }
                }
                var wcl = new Dictionary<int, List<int>>();
                for (int i = 0; i < nn; i++)
                {
                    if (!wsig[i]) continue;
                    int r = Find(i);
                    if (!wcl.TryGetValue(r, out var l)) wcl[r] = l = new List<int>(4);
                    l.Add(i);
                }
                var wkeys = new List<int>(wcl.Keys);
                wkeys.Sort();
                foreach (int r in wkeys)
                {
                    var ns = wcl[r];
                    ns.Sort();
                    int root = ns[0];
                    foreach (int n in ns) inCluster[n] = root;
                    if (BuildCluster(ns, root, true)) Counts.warrantSignals++;
                    else foreach (int n in ns) inCluster[n] = -1;
                }
            }

            var stopKeys = new List<int>(stopAt.Keys);
            stopKeys.Sort();
            foreach (int n in stopKeys)
            {
                var sj = stopAt[n];
                if (inCluster[n] >= 0) continue;                       // a warrant's signal took it
                Finish(map, sj, n);
                bool stopsHere = false;
                foreach (var a in sj.approaches) if (a.ctl == 2) stopsHere = true;
                if (!stopsHere) { if (sj.warrant) M.yieldJ++; else Counts.osmYieldJ++; }
                else if (sj.warrant) { if (sj.allWay) Counts.warrantAllWay++; else Counts.warrantStopJ++; Counts.warrantStopApp += sj.approaches.Count; }
                else { Counts.osmStopJ++; if (sj.allWay) Counts.osmAllWay++; }
            }

            // ---- the signals' phases and plans, over every signal junction
            PlanSignals(map);

            int sigs = 0, sigApp = 0, stops = 0, stopApp = 0;
            foreach (var j in junctions) { if (j.signal) { sigs++; sigApp += j.approaches.Count; } else { stops++; stopApp += j.approaches.Count; } }
            Debug.Log($"[City] junction controls: {sigs} signalised junctions ({sigApp} approaches), {stops} stop/yield-controlled ({stopApp} approaches) from {map.tagged.Length} tagged nodes, {flags.Count} stop tags; " + ControlReport() + "; " + Signals2Report() + "; " + MitreReport() + "; " + MapCtlReport() + (CityMeshes.CrossPlanOn ? "; " + CpReport() : "") + $"; DOT-3 switches: MAPCTL {(MapCtlOn ? "on" : "off")}, TURNLANES {(CityMeshes.TurnLanesOn ? "on" : "off")}, DOTNOSE {(CityMeshes.DotNoseOn ? "on" : "off")}, TURNGUIDE {(TurnGuideOn ? "on" : "off")}");
        }

        /// <summary>The approach an edge makes into node n, if it makes one.</summary>
        static readonly List<Crosswalk> cwPending = new List<Crosswalk>(8);

        static readonly List<LineModel.LineAt> stopLines = new List<LineModel.LineAt>(16);

        static bool MakeApproach(CityMap map, CityMeshes.Trims trims, CityMap.Edge e, int n, out Approach a, float stopBack = StopBackM)
        {
            a = default;
            if (e.a == e.b || e.tunnel || e.roundabout) return false;
            if (trims.Internal(e.index)) return false;                // inside a junction cluster (roads pass L7)
            if (e.cls >= 5 && !e.link) return false;                  // no freeway mainline
            if (e.oneway && e.a == n) return false;                   // it leaves the junction
            if (e.length < 6f) return false;
            bool atB = e.b == n;
            float trim = trims.TrimAt(e, n);
            float sMouth = atB ? e.length - trim : trim;
            float sStop = atB ? sMouth - stopBack : sMouth + stopBack; if (CityMeshes.PaintPlanOn) sStop = CityMeshes.PpStopS(e, atB, sStop);   // (PAINTPLAN) at the bar the photo shows
            if (sStop < 1f || sStop > e.length - 1f) return false;
            if (e.ElevatedAt(sStop)) return false;
            var tan = e.TangentAt(sStop);
            var u = atB ? tan : -tan;
            int sideR = atB ? 1 : -1;                                 // travel-right as a side of the points
            float edgeR = e.PaveEdgeM(sStop, sideR), edgeL = e.PaveEdgeM(sStop, -sideR);
            // (ROADSALL) the lanes end where the lanes end: not across a parking lane the lane plan paves beside them (0 with the plan off)
            float extraR = LineModel.PlanExtra(e, sStop, sideR); edgeR -= extraR; edgeL -= LineModel.PlanExtra(e, sStop, -sideR);
            float inL, inR = edgeR - 0.3f, inLNom = float.NaN;
            int lanesIn;
            if (e.oneway)
            {
                inL = -edgeL + 0.3f; lanesIn = e.lanes;
                // medians round 5b (review r5 #10, n10229): a refuge carriageway's
                // pavement runs on past its inner (yellow) edge line to the
                // island - the bar stops at that line, as live's does
                if (LineModel.RefugeOf(e.index) != null)
                {
                    LineModel.LinesAt(e, sStop, stopLines);
                    float left = float.MaxValue;
                    foreach (var l in stopLines) left = Mathf.Min(left, atB ? -l.lat : l.lat);
                    if (left < inR - 2.4f) inL = Mathf.Max(inL, left + 0.15f);
                }
            }
            else
            {
                // the middle between the two directions (roads pass L2: the line
                // set's double yellow or TWLTL centre, which on an uneven split
                // is not the lanes' centre; + = left of a->b), in travel-right
                // metres, and the lanes that come IN: nF arriving at b, nB at a
                float divider = atB ? -LineModel.DividerLat(e) : LineModel.DividerLat(e);
                bool twltl = e.hasLset ? e.lsCentre == 2 : e.turnLane;
                divider += atB ? -LineModel.PlanShift(e, sStop) : LineModel.PlanShift(e, sStop);   // (ROADSALL) the lanes stand on the surveyed centre
                inL = divider + (twltl ? 1.7f : 0.15f);
                // ROUND J (J2, PSX_CITY_JFIX_BARS): the bar ends at the centre line AS DRAWN here - the yellow
                // nearest the approach's lanes - not at the line set's nominal divider, which the lane fit, a
                // relay, a taper or a split's start move the drawn line off (the owner's 12-07 shot: the bar ran
                // on past the double yellow over the oncoming lanes)
                inLNom = inL;
                if (JunctionFix.BarsOn && DrawnCentre(e, sStop, atB, out float yIn)) inL = yIn + 0.15f;
                lanesIn = e.hasLset ? (atB ? e.lsNF : e.lsNB) : Mathf.Max(1, (e.lanes - (e.turnLane ? 1 : 0)) / 2);
                // (LANES-8) the centre lane is this traffic's own turn lane here: the bar runs across it as well (0 with the plan off)
                if (CityMeshes.CentrePocketM(e, !atB) > Mathf.Abs(sStop - (atB ? e.length : 0f))) { inL -= RoadProfiles.LaneM - 0.4f; inLNom -= RoadProfiles.LaneM - 0.4f; lanesIn++; }
            }
            if (inR - inL < 2.4f) inL = inR - 2.4f;
            // (LANES-13) with a lane plan on the bar ends 15 cm short of the yellow line it comes to, it does not run onto it
            if (CityMeshes.SurveyLanesOn && !(CityMeshes.CentrePocketM(e, !atB) > Mathf.Abs(sStop - (atB ? e.length : 0f))))
            {
                LineModel.LinesAt(e, sStop, stopLines); var lyB = LineModel.LayoutOf(e); float at0 = inL;
                foreach (var l in stopLines)
                {
                    byte kd = lyB.kind[l.k]; float x = atB ? -l.lat : l.lat;
                    if ((kd == LineModel.KYellow || kd == LineModel.KYellowDash || (e.oneway && (kd == LineModel.KEdgeP || kd == LineModel.KEdgeM))) && Mathf.Abs(x - at0) < 0.6f) inL = Mathf.Max(inL, x + 0.25f);
                }
            }
            if (float.IsNaN(inLNom)) inLNom = inL;
            if (inR - inLNom < 2.4f) inLNom = inR - 2.4f;
            a = new Approach
            {
                edge = e.index, node = n, sStop = sStop, at = e.PointAt(sStop), u = u,
                inL = inL, inR = inR, extraR = extraR, inLNom = inLNom, lanesIn = Mathf.Clamp(lanesIn, 1, 6), roadY = e.YAt(sStop),
            };
            return true;
        }

        /// <summary>Round J (J2): the centre line as the model draws it at s on a two-way edge - the yellow
        /// line nearest the lanes arriving at the edge's b end (<paramref name="atB"/>) or a end - in the
        /// approach's travel-right metres (the frame of <see cref="Approach.inL"/>). False: no yellow there (an
        /// unmarked street: the nominal divider holds). Public for the sanity check.</summary>
        public static bool DrawnCentre(CityMap.Edge e, float s, bool atB, out float x)
        {
            x = 0f;
            if (e == null || e.oneway) return false;
            LineModel.LinesAt(e, s, stopLines);
            var lay = LineModel.LayoutOf(e);
            bool any = false; float best = float.MinValue;
            foreach (var l in stopLines)
            {
                if (l.k < 0 || l.k >= lay.kind.Length) continue;
                byte kd = lay.kind[l.k];
                if (kd != LineModel.KYellow && kd != LineModel.KYellowDash) continue;
                float xr = atB ? -l.lat : l.lat;        // travel-right
                if (xr > best) { best = xr; any = true; }
            }
            if (any) x = best;
            return any;
        }

        static void Finish(CityMap map, Junction j, int seed)
        {
            j.id = junctions.Count;
            var c = Vector2.zero; float y = float.MinValue;
            foreach (int n in j.nodes) { c += map.nodes[n]; y = Mathf.Max(y, map.nodeY[n]); }
            j.centre = c / j.nodes.Length;
            foreach (var a in j.approaches) y = Mathf.Max(y, a.roadY);
            j.roadY = y;
            j.uptown = CityPoles.Uptown(map, j.centre);
            // a signal's phases, plan and channels: PlanSignals, once every
            // junction stands (two may run as one controller)
            junctions.Add(j);
            long k = Key(Mathf.FloorToInt(j.centre.x / CityMeshes.TileSize), Mathf.FloorToInt(j.centre.y / CityMeshes.TileSize));
            if (!byTile.TryGetValue(k, out var l)) byTile[k] = l = new List<Junction>(4);
            l.Add(j);
        }

        // ==================================================================
        //  A TILE
        // ==================================================================

        public struct Head { public Vector3 pos; public Vector2 face; public byte group; public ushort channel; }
        public struct Stop { public Vector3 foot; public Vector2 face; public int edge; }

        public sealed class SignalTile
        {
            public int tx, tz;
            public Mesh mesh, lamps, halos;
            /// <summary>Signal poles (solid), world: foot and top.</summary>
            public readonly List<(Vector3 foot, float top)> poles = new List<(Vector3, float)>();
            /// <summary>Round 3e: the pedestals' colliders as their posts are drawn (a post-mounted
            /// head's 0.115 m post and its 0.34 m cast base, turned to face the approach): world
            /// centre, size (x across, y up, z along the face) and the face's yaw. A pole of
            /// <see cref="poles"/> with an entry here gets these instead of the pole's box.</summary>
            public readonly List<(Vector3 centre, Vector3 size, float yaw)> postBoxes = new List<(Vector3, Vector3, float)>();
            public readonly HashSet<int> postPoles = new HashSet<int>();
            public readonly List<Stop> yields = new List<Stop>();
            public readonly List<Head> heads = new List<Head>();
            public readonly List<Stop> stops = new List<Stop>();
            public int junctions, signalJunctions, mastArms, spanWires, stopBars, refused;
            /// <summary>Round 3: the heads every signalised approach of the tile's
            /// junctions shows, and how they are carried (the head census).</summary>
            public readonly List<ApproachHeads> approachHeads = new List<ApproachHeads>();
            /// <summary>The heads tool's why-none lines (<see cref="DiagNoHead"/>).</summary>
            public readonly List<string> diag = new List<string>();
            /// <summary>Round 3's fallbacks: far-left mast arms, heads on a pole's
            /// side, post-mounted heads.</summary>
            public int leftArms, poleHeads, postHeads, backSpans, nearSupps;
            /// <summary>The halos' lens codes (channel << 2 | colour), in mesh order.</summary>
            public ushort[] haloLens;
            public float ms;
        }

        /// <summary>The heads facing one signalised approach (junction id, its
        /// index in Junction.approaches) and what carries them (How* bits).</summary>
        public struct ApproachHeads { public int junction, approach, heads, view; public byte how; }
        public const byte HowSpan = 1, HowMast = 2, HowMastLeft = 4, HowPole = 8, HowPostFar = 16, HowPostLeft = 32, HowPostNear = 64;

        /// <summary>
        /// ROAD LOGIC JUNCTIONS, ROUND 3 - EVERY SIGNALISED APPROACH SHOWS ITS
        /// HEADS (PSX_CITY_HEADS=0: the before). The span wire and the far-right
        /// mast arm could both be refused - every foot on the occupancy mask, the
        /// arm out of reach - and nothing else was tried, so a signal ran with no
        /// head in its drivers' view (Colony Road at Carnegie Boulevard). Now:
        /// one lane's approach hangs TWO heads 2.4 m apart (MUTCD: two signal
        /// faces at least for the through movement, 8 ft apart), and an approach
        /// short of two after the wire or its arm gets, in this order, a mast
        /// arm from its FAR-LEFT corner (the one corner free), a head on the
        /// side of the pole already standing at its far-right corner, a
        /// post-mounted head (a 1990s pedestal: 4.5 in post, three 12 in
        /// incandescent sections, the housing's bottom 2.9 m up) at the far-right
        /// corner, the far-left, then beside its stop line. Every new foot passes
        /// the same test as the poles' (off every lane and fan, no building, lot,
        /// driveway, water, deck, lamp or sign, no race run-off) and keeps off
        /// the crosswalks' curb ramps.
        /// </summary>
        public static bool HeadsEvery = System.Environment.GetEnvironmentVariable("PSX_CITY_HEADS") != "0";
        /// <summary>A tool's switch: every approach left with no head in view gets a line on
        /// <see cref="SignalTile.diag"/> - what stands in each of its view's feet.</summary>
        public static bool DiagNoHead;

        const float PoleW = 0.32f, ArmW = 0.16f, MaxArmM = 14.5f, ReadArmM = 18f;
        const float HeadW = 0.36f, HeadH = 1.06f, HeadD = 0.26f, LensM = 0.25f, LensStep = 0.34f;
        const float PlateW = 0.62f, PlateH = 1.30f;
        const float HeadClearM = 4.9f;          // the bottom of a head over the road (MUTCD 4.6-5.8 m)
        const float SignM = 0.76f, SignBottomM = 2.1f, PostW = 0.07f;
        const float BarM = 0.45f;
        public const float FootSinkM = 0.3f;
        public const float PoleColliderW = 0.36f;

        public static readonly Color32 CellMetal = new Color32(0, 0, 127, 255), CellBlack = new Color32(128, 0, 127, 255),
                                       CellStop = new Color32(0, 128, 127, 255), CellPaint = new Color32(128, 128, 127, 255);

        static CityMap mapNow;
        static CityMeshes.Trims trimsNow;
        static Dictionary<long, List<CityBuildings.B>> buildingsNow;
        static RoadsideOccupancy occNow;
        static Vector2 tileMin, tileMax;

        /// <summary>
        /// A tile's junction furniture and its three meshes (world space moved
        /// to the tile's origin). Marks every foot on <paramref name="occ"/>.
        /// Deterministic: the same junctions, whichever tile asks first.
        /// </summary>
        public static SignalTile Build(CityMap map, CityMeshes.Trims trims, Dictionary<long, List<CityBuildings.B>> buildings,
                                       CityMeshes.TileMeshes tm, RoadsideOccupancy occ, int tx, int tz)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var st = new SignalTile { tx = tx, tz = tz }; WoodStart(tx, tz);
            if (!Enabled || map == null) return st;
            Ensure(map, trims);
            if (!byTile.TryGetValue(Key(tx, tz), out var list)) { if (!CityMeshes.RoundaboutOn) return st; list = new List<Junction>(); }
            mapNow = map; trimsNow = trims; buildingsNow = buildings; occNow = occ;
            float ts = CityMeshes.TileSize;
            tileMin = new Vector2(tx * ts, tz * ts); tileMax = tileMin + Vector2.one * ts;
            Begin();
            try
            {
                furnished.Clear();
                foreach (var j in list) Furnish(j, st);
                // round 3c: every junction's own wire or arms first, then the supplements -
                // a post or pole one junction adds never takes the corner another's wire
                // stands on (14 approaches showed fewer heads than before round 3)
                if (HeadsEvery) foreach (var j in list) if (furnished.ContainsKey(j.id)) FurnishMore(j, st);
                furnished.Clear();
                RingYields(st);
            }
            finally { occNow = null; }
            var origin = tm != null ? tm.origin : new Vector3(tileMin.x, 0f, tileMin.y);
            st.mesh = End(origin, "junctionFurniture");
            st.lamps = EndLamps(origin);
            st.halos = EndHalos(origin, out st.haloLens);
            st.ms = (float)clock.Elapsed.TotalMilliseconds;
            return st;
        }

        static void Furnish(Junction j, SignalTile st)
        {
            st.junctions++;
            // the stop bars: every signal approach and every STOP (a yield
            // has the road paint's yield line)
            // (road-surface stage 1) a junction drawn as one MEASURED surface: no stop bar is painted at the rule's place (the
            // control trim still stops the traffic there); a bar at the measured place needs the lanes' measure (HANDOFF.md)
            bool measured = false;
            if (CityMeshes.RoadSurfaceOn && j.nodes != null) foreach (int jn in j.nodes) measured |= JunctionSurfaces.MeasuredNode(jn);
            // DOT-1 (PSX_CITY_DOTMARKS=1): a STOP approach's bar only where its sign stands (below)
            bool dot = CityMeshes.DotMarksOn;
            foreach (var a in j.approaches) { if (measured || (!j.signal && a.ctl != 2) || (dot && !j.signal)) continue; StopBar(a); st.stopBars++; }
            if (dot && !measured) { DotExtensions(mapNow, trimsNow, j, true); if (j.signal) { DotCrosswalkPaint(mapNow, j); CpGapPaint(mapNow, j); CpFanPaint(mapNow, trimsNow, j); } FanArrowPaint(mapNow, trimsNow, j); }
            if (TurnGuideOn && !measured) DotTurnGuides(mapNow, trimsNow, j, true);
            if (CityMeshes.TurnLanesOn && !measured) DotSignalLanes(mapNow, trimsNow, j);   // DOT-3 round 3: an unmarked multi-lane signal approach's lines and arrows   // DOT-3 item 4 (PSX_CITY_TURNGUIDE=1): dual lefts only
            if (!j.signal)
            {
                foreach (var a in j.approaches)
                {
                    if (a.ctl != 2 || RingArm(j, a)) continue;
                    if (!CityMeshes.IpTurnBay(mapNow, mapNow.edges[a.edge]) && PlaceStop(a, out var s)) { st.stops.Add(s); EmitStopSign(s, a); if (dot && !measured) { StopBar(a); st.stopBars++; Dot.bars++; } }
                    else { st.refused++; if (dot) Dot.barsNoSign++; }
                }
                return;
            }
            st.signalJunctions++;
            int n = j.approaches.Count;
            furnishJ = j;
            if (furnishHeads.Length < n) { furnishHeads = new int[n]; furnishView = new int[n]; furnishHow = new byte[n]; furnishFar = new float[n]; furnishNear = new bool[n]; }
            for (int i = 0; i < n; i++) { furnishHeads[i] = 0; furnishView[i] = 0; furnishHow[i] = 0; furnishFar[i] = float.MaxValue; furnishNear[i] = false; }
            jPoles.Clear(); poleUsed.Clear(); cornerNow = null; jWires.Clear();
            var corner = new Vector2?[n];
            try
            {
                // each approach's far-right corner
                for (int i = 0; i < n; i++)
                    if (FarCorner(j, j.approaches[i], out var f)) corner[i] = f;
                // outside uptown: a span wire between an opposing pair's corners - on the
                // corners it stood on before round 3 (the first clear one up to 40 m on): its
                // heads hang over the lanes, in view, wherever its poles stand (round 3c: 13
                // of the 14 approaches with fewer heads lost a wire's heads when its corners
                // were looked for only within the view)
                howNow = HowSpan;
                var wireCorner = corner;
                if (!j.uptown && HeadsEvery)
                {
                    wireCorner = new Vector2?[n];
                    cornerAny = true;
                    try { for (int i = 0; i < n; i++) if (FarCorner(j, j.approaches[i], out var f)) wireCorner[i] = f; }
                    finally { cornerAny = false; }
                }
                int kind = WirePlace(j); woodNow = kind == 2;   // (MEDIANS, 12-28) wires and no arms where the photo shows them (CitySignals.WireKind.cs)
                if (!j.uptown && SpanWire(j, wireCorner, st)) st.spanWires++;
                else if (kind == 0)
                {
                    howNow = HowMast;
                    for (int i = 0; i < n; i++)
                    {
                        if (corner[i] == null) { st.refused++; continue; }
                        if (MastArm(j, j.approaches[i], corner[i].Value, st, 1)) st.mastArms++;
                        else st.refused++;
                    }
                }
                if (HeadsEvery)
                    furnished[j.id] = new FurnishState
                    {
                        heads = (int[])furnishHeads.Clone(), view = (int[])furnishView.Clone(), how = (byte[])furnishHow.Clone(),
                        far = (float[])furnishFar.Clone(), near = (bool[])furnishNear.Clone(),
                        poles = new List<Vector2>(jPoles), used = new HashSet<int>(poleUsed), corner = corner, wire = cornerNow
                    };
            }
            finally
            {
                woodNow = false; if (!HeadsEvery)
                    for (int i = 0; i < n; i++)
                        st.approachHeads.Add(new ApproachHeads { junction = j.id, approach = i, heads = furnishHeads[i], view = furnishView[i], how = furnishHow[i] });
                furnishJ = null;
            }
        }

        /// <summary>Round 3c: a junction's supplements, after every junction of its tile
        /// has its own wire or arms (Furnish saved where it got to).</summary>
        static void FurnishMore(Junction j, SignalTile st)
        {
            var fs = furnished[j.id];
            int n = j.approaches.Count;
            furnishJ = j;
            for (int i = 0; i < n; i++) { furnishHeads[i] = fs.heads[i]; furnishView[i] = fs.view[i]; furnishHow[i] = fs.how[i]; furnishFar[i] = fs.far[i]; furnishNear[i] = fs.near[i]; }
            jPoles.Clear(); jPoles.AddRange(fs.poles); poleUsed.Clear(); poleUsed.UnionWith(fs.used); cornerNow = fs.wire; jWires.Clear(); if (cornerNow != null) jWires.Add((cornerNow.A, cornerNow.B, 0));
            var corner = fs.corner;
            try
            {
                // round 3: two faces at least for every approach's through movement
                {
                    // suburban and arterial (span wires): the set-back wire first;
                    // uptown (mast arms): the arms and posts first, the wire last
                    int kind = WirePlace(j); woodNow = kind == 2; if (kind != 0) WirePlaceHang(j, st);
                    if (!j.uptown) BackSpan(j, st);
                    for (int i = 0; i < n; i++)
                        if (furnishView[i] < 2)
                        {
                            var was = CityMeshes.PoleFootOn && j.approaches[i].lanesIn >= 2 ? Mark.Take(i, st) : null; Supplement(j, i, corner[i], st);
                            // (MEDIANS-1225) two lanes or more and still short of two: the supplements off again, a wire or an arm of its own instead (CitySignals.OwnWire.cs)
                            if (was != null && furnishView[i] < 2) { was.Back(i, st); if (!OwnTwo(j, i, st)) Supplement(j, i, corner[i], st); }
                        }
                    if (j.uptown) BackSpan(j, st);
                    // a DEEP junction (a divided road crossed, a wide box: the nearest
                    // far-side face 120 ft or more past the stop line - Carnegie
                    // Boulevard at Colony Road, 45 m) reads small from the approach:
                    // a near-side supplemental face (MUTCD 4D.14), a post beside the
                    // stop line, else a head on a pole of the junction's there
                    for (int i = 0; i < n; i++)
                    {
                        if (furnishView[i] == 0 || furnishNear[i] || furnishFar[i] < DeepM) continue;
                        var a = j.approaches[i];
                        howNow = HowPostNear;
                        if (NearRight(j, a, out var nf)) { PostHead(a, nf, st); st.postHeads++; st.nearSupps++; }
                        else if (JunctionPole(a, i, false, out int pn))
                        {
                            howNow = HowPole;
                            PoleHead(a, jPoles[pn], st);
                            poleUsed.Add(pn * 64 + i);
                            st.poleHeads++; st.nearSupps++;
                        }
                    }
                    // round 3c: still none in view - set back past what fills its corners
                    for (int i = 0; i < n; i++)
                        if (furnishView[i] == 0) SetBack(j, i, st);
                    if (CityMeshes.PoleFootOn) for (int i = 0; i < n; i++) if (furnishView[i] == 0) OwnWire(j, i, st);   // (MEDIANS-1225) CitySignals.OwnWire.cs
                }
            }
            finally
            {
                CornerWireNow(j, st); woodNow = false;
                for (int i = 0; i < n; i++)
                    st.approachHeads.Add(new ApproachHeads { junction = j.id, approach = i, heads = furnishHeads[i], view = furnishView[i], how = furnishHow[i] });
                if (DiagNoHead && HeadsEvery)
                    for (int i = 0; i < n; i++)
                        if (furnishView[i] == 0) st.diag.Add($"junction {j.id} approach {i} e{j.approaches[i].edge} '{mapNow.edges[j.approaches[i].edge].name}': " + WhyNoFoot(j, i));
                furnishJ = null;
            }
        }

        // ---- round 3: the head census and the fallbacks ---------------------

        static Junction furnishJ;
        /// <summary>Round 3c: where Furnish got to per junction (its wire or arms), for
        /// FurnishMore's supplements after the tile's every junction has its own.</summary>
        sealed class FurnishState
        {
            public int[] heads, view; public byte[] how; public float[] far; public bool[] near;
            public List<Vector2> poles; public HashSet<int> used; public Vector2?[] corner; public CornerWire wire;
        }
        static readonly Dictionary<int, FurnishState> furnished = new Dictionary<int, FurnishState>();
        // (MEDIANS-1222, with the planned mouths) MUTCD 4D: a signal face stands 40 to 180 ft past the stop bar. With the bars and corners at the photo's
        // places a foot "just past the node" is 6 to 10 m from the bar on a small junction: the corners are looked for from 40 ft on first
        static bool PrimaryOn => CityMeshes.MouthPlanOn;
        const float PrimaryM = 12.5f, RunOffLessM = 5.5f, SigTrackM = 2.4f, NearCornerM = 27f;
        static bool cornerInRunOff;
        const float CurbLessM = 7f; static float runOffLess = RunOffLessM;
        // (12-28) read off the photo: 37.7 ft do (the second head of a wire that crosses at a slant hung 38 ft past the bar and was left out: Tryon at Martin Luther King); not 36, or the other direction is content with one head at 37 ft and gets no mast arm of its own
        static float SeenM(Approach a) => CityMeshes.PpZoneAt(a.at) ? 11.5f : PrimaryM - 0.3f;
        static bool PrimaryFirst(float t0) => PrimaryOn && t0 < PrimaryM;
        static float AlongOf(Approach a, Vector2 p) => Vector2.Dot(p - a.at, a.u);
        static bool CanPrimary(Junction j, Approach a)
        {
            for (int side = 1; side >= -1; side -= 2) if (SideCorner(j, a, side, 1.0f, PoleW * 0.5f, 3f, out var f, BackSpanM) && AlongOf(a, f) >= PrimaryM - 0.3f || SideCorner(j, a, side, FarPostOffM, SigBaseW * 0.5f, 2.5f, out f, BackSpanM) && InCone(a, f) && AlongOf(a, f) >= PrimaryM - 0.3f) return true;
            return false;
        }
        /// <summary>FarCorner looks past the view (as before round 3): a span wire's corners.</summary>
        static bool cornerAny;
        static int[] furnishHeads = new int[0], furnishView = new int[0];
        /// <summary>Per approach: the nearest far-side head in view (m past the stop
        /// line), and whether one in view stands short of the junction.</summary>
        static float[] furnishFar = new float[0];
        static bool[] furnishNear = new bool[0];
        /// <summary>120 ft: a far-side face further than this from the stop line takes a
        /// near-side supplement (the 1971 MUTCD's limit; 2009's 4D.14 asks for judgment
        /// from 150 ft and requires one past 180 ft; 100 ft put posts at 720 approaches,
        /// not the period's span-wire look).</summary>
        const float DeepM = 36.6f;
        static byte[] furnishHow = new byte[0];
        /// <summary>The junction's mast-arm and span poles (a head can go on
        /// their side), and which approach already has one on which pole.</summary>
        static readonly List<Vector2> jPoles = new List<Vector2>(8);
        static readonly HashSet<int> poleUsed = new HashSet<int>();
        static byte howNow;

        /// <summary>IN THE DRIVER'S VIEW (MUTCD 4D.14: a primary face 40 to 180 ft beyond
        /// the stop line, a near-side face a supplement): from 6 m short of the stop
        /// line to 55 m past it, within 20 m either side of the lanes' middle. A
        /// head the first clear corner put 60 m on down the road (Colony Road at
        /// Carnegie Boulevard) is not one the driver reads.</summary>
        public const float ViewNearM = -6f, ViewFarM = 55f, ViewLatM = 20f;

        public static bool InView(Approach a, Vector2 p)
        {
            var d = p - a.at;
            float along = Vector2.Dot(d, a.u), lat = Vector2.Dot(d, a.Right) - (a.inL + a.inR) * 0.5f;
            return along >= ViewNearM && along <= ViewFarM && Mathf.Abs(lat) <= ViewLatM;
        }

        /// <summary>(MEDIANS-1222) In view as MUTCD 4D.13 has it: inside 20 degrees either side of the lanes' middle, seen from 10 ft behind the bar.</summary>
        static bool InCone(Approach a, Vector2 p)
        {
            if (!InView(a, p)) return false; if (!PrimaryOn) return true; var d = p - a.at; return Mathf.Abs(Vector2.Dot(d, a.Right) - (a.inL + a.inR) * 0.5f) <= 0.364f * (Vector2.Dot(d, a.u) + 3f);
        }

        /// <summary>The housing's bottom over the ground of a post- or
        /// pole-mounted head (MUTCD: 8 to 15 ft over the sidewalk), the
        /// pedestal's post (4.5 in) and its cast base.</summary>
        const float PostHeadBottomM = 2.9f, SigPostW = 0.115f, SigBaseW = 0.34f, SigBaseH = 0.42f;

        /// <summary>Approaches with NO head in view: a span wire between corners SET
        /// BACK past whatever keeps the near ones clear (a city race route's 8 m
        /// run-off either side - Tryon Street uptown and north - lots, lamps), its
        /// heads over those approaches only, in their view.</summary>
        static void BackSpan(Junction j, SignalTile st)
        {
            int n = j.approaches.Count;
            bool[] want = null;
            for (int i = 0; i < n; i++) if (furnishView[i] == 0) { if (want == null) want = new bool[n]; want[i] = true; }
            if (want == null) return;
            var back = new Vector2?[n];
            for (int i = 0; i < n; i++)
                if (SideCorner(j, j.approaches[i], 1, 1.0f, PoleW * 0.5f, 3f, out var fb, BackSpanM)) back[i] = fb;
            howNow = HowSpan;
            if (SpanWire(j, back, st, want)) { st.spanWires++; st.backSpans++; }
        }

        /// <summary>An approach short of two faces after its wire or arm: a far-left
        /// mast arm (none at all), a head on its far-right pole, post-mounted heads
        /// at the far-right corner, the far-left, beside the stop line.</summary>
        static void Supplement(Junction j, int i, Vector2? farRight, SignalTile st)
        {
            var a = j.approaches[i];
            if (furnishView[i] == 0 && SideCorner(j, a, -1, 1.0f, PoleW * 0.5f, 3f, out var fl))
            {
                howNow = HowMastLeft;
                if (MastArm(j, a, fl, st, -1)) { st.mastArms++; st.leftArms++; }
            }
            // a head on the side of a pole of this junction's own on the far side
            // (its far-right, the cross street's that stands at its far left)
            for (int k = 0; k < 2 && furnishView[i] < 2; k++)
            {
                if (!JunctionPole(a, i, true, out int pi)) break;
                howNow = HowPole;
                PoleHead(a, jPoles[pi], st);
                poleUsed.Add(pi * 64 + i);
                st.poleHeads++;
            }
            for (int pass = 0; pass < 3 && furnishView[i] < 2; pass++)
            {
                Vector2 f;
                bool ok;
                if (pass == 0)
                {
                    howNow = HowPostFar;
                    ok = farRight != null && InCone(a, farRight.Value) && PostFootOk(j, a, farRight.Value, FarPostOffM);
                    f = ok ? farRight.Value : default;
                    if (!ok) ok = SideCorner(j, a, 1, FarPostOffM, SigBaseW * 0.5f, 2.5f, out f);
                }
                else if (pass == 1) { howNow = HowPostLeft; ok = SideCorner(j, a, -1, FarPostOffM, SigBaseW * 0.5f, 2.5f, out f); }
                else { howNow = HowPostNear; ok = NearRight(j, a, out f); }
                if (!ok || PrimaryOn && furnishHeads[i] >= 2 && AlongOf(a, f) < PrimaryM - 0.3f) continue;
                PostHead(a, f, st);
                st.postHeads++;
            }
            // last: a near-side head on a pole of the junction's beside the approach
            if (furnishView[i] < 2 && !(PrimaryOn && furnishHeads[i] >= 2) && JunctionPole(a, i, false, out int pn))
            {
                howNow = HowPole;
                PoleHead(a, jPoles[pn], st);
                poleUsed.Add(pn * 64 + i);
                st.poleHeads++;
            }
        }

        /// <summary>Round 3c: an approach still with NO head in view after its wire or arm
        /// and the supplements (a race run-off, a lot's or a lamp's ground, the junction's
        /// other roads all round its corners - Dalton Avenue / North Tryon Street): a mast
        /// arm from a pole set back as far as a set-back wire's (14 m past the pavement),
        /// far right then far left; a post there; a near-side post from 6 m short of the
        /// line, right then left. Never in a lane, a building, a run-off, on a curb ramp
        /// (FootOk, OnCurbRamp), and only where the head is in the driver's view.</summary>
        static void SetBack(Junction j, int i, SignalTile st)
        {
            var a = j.approaches[i];
            // (MEDIANS-1222) uptown the walks and buildings stand close: a mast arm on the corner itself, behind the kerb, also along a race street
            // (its run-off there leaves no place between the buildings, and the heads hung 6 m past the bar at the side)
            // (12-28) and at every place read off the photo, wherever it lies: there the poles stand right behind the curb (South Tryon at Bland had no signal for either direction); a second round
            // looks up to 14 m out (North Tryon at 6th: the first free ground is 16 ft from the curb). In steps of 16 in, not 4 ft (the free strip there is narrower than a step), and on the corners
            // before the block (North Tryon at 9th: the arm stood 80 ft past the crossing). A corner whose walk is narrow (buildings 16 ft from the curb) takes the pole 4 ft behind the curb, in the line of
            // the lamps, before an arm past the junction does (North Tryon at 6th, southbound: 80 ft past it, on the left)
            bool read = PrimaryOn && CityMeshes.PpZoneAt(a.at);
            if (WhyAsk != null && WhyAsk.Contains(j.id + ":" + i)) WhyMap(j, a, i);
            if (PrimaryOn && (read || CityMeshes.InsideI277(a.at)) && furnishView[i] == 0)
                try { cornerInRunOff = true; for (int round = 0; round < (read ? 6 : 1); round++) { runOffLess = read && round >> 1 == 1 ? CurbLessM : RunOffLessM; for (int side = 1; side >= -1 && furnishView[i] == 0; side -= 2) if (SideCorner(j, a, side, 1.0f, PoleW * 0.5f, 3f, out var fr, (round & 1) == 0 ? 4.8f : BackSpanM, read ? 0.4f : 0f, read && round < 4 ? NearCornerM : ViewFarM) && AlongOf(a, fr) >= PrimaryM - 0.3f) { howNow = side > 0 ? HowMast : HowMastLeft; if (MastArm(j, a, fr, st, side)) { st.mastArms++; if (side < 0) st.leftArms++; } } } }
                finally { cornerInRunOff = false; runOffLess = RunOffLessM; }
            if (PrimaryOn && furnishView[i] == 0 && furnishHeads[i] >= 2 && !CanPrimary(j, a)) return;   // (two faces nearer than 40 ft and no place farther on: they stay the ones)
            for (int side = 1; side >= -1 && furnishView[i] == 0; side -= 2)
                if (SideCorner(j, a, side, 1.0f, PoleW * 0.5f, 3f, out var f, BackSpanM))
                {
                    howNow = side > 0 ? HowMast : HowMastLeft;
                    if (MastArm(j, a, f, st, side)) { st.mastArms++; if (side < 0) st.leftArms++; }
                }
            for (int side = 1; side >= -1 && furnishView[i] == 0; side -= 2)
                if (SideCorner(j, a, side, FarPostOffM, SigBaseW * 0.5f, 2.5f, out var f, BackSpanM) && InCone(a, f))
                {
                    howNow = side > 0 ? HowPostFar : HowPostLeft;
                    PostHead(a, f, st); st.postHeads++;
                }
            for (int side = 1; side >= -1 && furnishView[i] == 0; side -= 2)
                if (!(PrimaryOn && furnishHeads[i] >= 2) && NearSide(j, a, side, out var f))
                {
                    howNow = HowPostNear;
                    PostHead(a, f, st); st.postHeads++;
                }
            // last: anywhere in the view the corners leave room - the ground between the
            // stop line and the far side too (an uptown corner's run-off and buildings
            // leave a foot only there: North Tryon Street at West 8th Street)
            for (int side = 1; side >= -1 && furnishView[i] == 0; side -= 2)
                if (ViewFoot(j, a, side, out var f) && !(PrimaryOn && furnishHeads[i] >= 2 && AlongOf(a, f) < PrimaryM - 0.3f))
                {
                    howNow = side > 0 ? HowPostFar : HowPostLeft;
                    PostHead(a, f, st); st.postHeads++;
                }
        }

        /// <summary>The first clear post foot anywhere in approach a's view on
        /// <paramref name="side"/>: nearest the road first; 12 m past the stop line on
        /// (a primary face's 40 ft), then back from there to 6 m short of it.</summary>
        static bool ViewFoot(Junction j, Approach a, int side, out Vector2 foot)
        {
            foot = default;
            float edgeLat = side > 0 ? a.inR + a.extraR : LeftEdge(a);
            for (float o = 0.9f; o <= BackSpanM; o += 1.2f)
                for (float k = 0f; k <= (ViewFarM - ViewNearM) / 1.5f; k += 1f)
                {
                    float t = (PrimaryOn ? PrimaryM : 12f) + k * 1.5f;
                    if (t > ViewFarM) t = 12f - (t - ViewFarM);
                    if (t < ViewNearM) break;
                    var f = a.at + a.Right * (edgeLat + side * (0.3f + o)) + a.u * t;
                    if (!InCone(a, f) || !PostFootOk(j, a, f)) continue;
                    foot = f;
                    return true;
                }
            return false;
        }

        /// <summary>A near-side post's foot set back: from the stop line to 6 m short of it
        /// (and 3 m past), 0.9 m to 14 m out past the pavement on <paramref name="side"/>.</summary>
        static bool NearSide(Junction j, Approach a, int side, out Vector2 foot)
        {
            foot = default;
            float edgeLat = side > 0 ? a.inR + a.extraR : LeftEdge(a);
            for (float o = 0.9f; o <= BackSpanM; o += 1.0f)
                for (float t = 0f; t >= ViewNearM; t -= 1f)
                    for (int k = 0; k < 2; k++)
                    {
                        float tt = k == 0 ? t : -t * 0.5f;   // and a little past the line
                        var f = a.at + a.Right * (edgeLat + side * (0.3f + o)) + a.u * tt;
                        if (!InCone(a, f) || !PostFootOk(j, a, f)) continue;
                        foot = f;
                        return true;
                    }
            return false;
        }

        /// <summary>The junction's pole best placed to carry a head for approach
        /// a (index i): on its far side in the driver's view (<paramref name="far"/>),
        /// else beside it short of the junction; none it already uses.</summary>
        static bool JunctionPole(Approach a, int i, bool far, out int best)
        {
            best = -1;
            float bestScore = float.MaxValue, mid = (a.inL + a.inR) * 0.5f;
            for (int k = 0; k < jPoles.Count; k++)
            {
                if (poleUsed.Contains(k * 64 + i)) continue;
                var d = jPoles[k] - a.at;
                float along = Vector2.Dot(d, a.u), lat = Vector2.Dot(d, a.Right) - mid;
                if (Mathf.Abs(lat) > ViewLatM) continue;
                if (far ? (along < (PrimaryOn ? PrimaryM - 0.3f : 4f) || along > ViewFarM) : (along < ViewNearM || along >= 4f)) continue;
                float score = Mathf.Abs(lat) + Mathf.Abs(along - 20f) * 0.3f;
                if (score < bestScore) { bestScore = score; best = k; }
            }
            return best >= 0;
        }

        /// <summary>A post-mounted head's foot: the poles' test, its own ground
        /// near the road's, off the crosswalks' curb ramps.</summary>
        static bool PostFootOk(Junction j, Approach a, Vector2 f, float offM = 0.6f)
            => FootOk(f, offM, SigBaseW * 0.5f) && Mathf.Abs(Ground(f) - a.roadY) <= 2.5f && !OnCurbRamp(j, f, SigBaseW * 0.5f);

        /// <summary>A far-corner post keeps the poles' 1 m off the pavement (a turn that
        /// clips the corner's kerb must not reach it); beside the stop line a STOP
        /// sign's 0.6 m (MUTCD: 2 ft behind the kerb face).</summary>
        const float FarPostOffM = 1.0f;

        /// <summary>A set-back span wire's poles: up to this far past the pavement
        /// (a race run-off's 8 m and a pole's room).</summary>
        const float BackSpanM = 14f;

        /// <summary>The approach's far corner on its right (<paramref name="side"/>
        /// 1, FarCorner's walk) or its LEFT (-1: along the line just outside the
        /// road's left pavement edge - beyond the oncoming lanes, or a divided
        /// road's median - on across the junction): the first clear spot.</summary>
        static bool SideCorner(Junction j, Approach a, int side, float offM, float r, float dyMax, out Vector2 foot, float maxOut = 4.8f, float fine = 0f, float maxAlong = ViewFarM)
        {
            foot = default;
            var rt = a.Right;
            var node = mapNow.nodes[a.node];
            float t0 = Vector2.Dot(node - a.at, a.u) + 2f;
            float edgeLat = side > 0 ? a.inR + a.extraR : LeftEdge(a);
            for (int pass = PrimaryFirst(t0) ? 0 : 1; pass < 2; pass++)
            for (float extra = offM + r; extra <= maxOut; extra += fine > 0f ? fine : 1.2f)
                for (float t = pass == 0 ? PrimaryM : t0; t <= t0 + 40f && t <= maxAlong; t += fine > 0f ? fine : 1.5f)
                {
                    var f = a.at + rt * (edgeLat + side * (0.3f + extra)) + a.u * t;
                    if (!FootOk(f, offM, r)) continue;
                    if (Mathf.Abs(Ground(f) - a.roadY) > dyMax) continue;
                    if (OnCurbRamp(j, f, r)) continue;
                    foot = f;
                    return true;
                }
            return false;
        }

        /// <summary>The road's left pavement edge at the stop line, as an offset
        /// right of the approach's line (negative: its left).</summary>
        static float LeftEdge(Approach a)
        {
            var e = mapNow.edges[a.edge];
            bool towardB = e.b == a.node;
            // PaveEdgeM: side > 0 the extent right of a->b, else left of it
            float left = towardB ? e.PaveEdgeM(a.sStop, -1) : e.PaveEdgeM(a.sStop, 1);
            return Mathf.Min(a.inL, -left);
        }

        /// <summary>Beside the stop line on the right (a STOP sign's walk): a
        /// near-side post-mounted head.</summary>
        static bool NearRight(Junction j, Approach a, out Vector2 foot)
        {
            foot = default;
            var r = a.Right;
            foreach (float o in StopOut)
                foreach (float t in StopAlong)
                {
                    var f = a.at + r * (a.inR + a.extraR + 0.3f + o) + a.u * t;
                    if (!PostFootOk(j, a, f)) continue;
                    foot = f;
                    return true;
                }
            return false;
        }

        static Dictionary<int, List<Crosswalk>> cwByJunction;
        static List<Crosswalk> cwByJunctionOf;

        /// <summary>Is a foot of radius r on a curb ramp: the landing behind
        /// either end of one of the junction's crosswalks (its width and 0.6 m
        /// either side along the road, 2.5 m back from the pavement edge)?</summary>
        static bool OnCurbRamp(Junction j, Vector2 f, float r)
        {
            if (crosswalks == null || crosswalks.Count == 0) return false;
            if (cwByJunctionOf != crosswalks || cwByJunction == null)
            {
                cwByJunction = new Dictionary<int, List<Crosswalk>>();
                foreach (var cw in crosswalks)
                {
                    if (!cwByJunction.TryGetValue(cw.junction, out var l)) cwByJunction[cw.junction] = l = new List<Crosswalk>(4);
                    l.Add(cw);
                }
                cwByJunctionOf = crosswalks;
            }
            if (!cwByJunction.TryGetValue(j.id, out var mine)) return false;
            foreach (var cw in mine)
            {
                var e = mapNow.edges[cw.edge];
                float sMid = (cw.sNear + cw.sFar) * 0.5f, halfAlong = Mathf.Abs(cw.sFar - cw.sNear) * 0.5f + 0.6f;
                var c = e.PointAt(sMid);
                var t = e.TangentAt(sMid);
                var rgt = new Vector2(t.y, -t.x);
                Vector2 d = f - c;
                float along = Mathf.Abs(Vector2.Dot(d, t)), across = Vector2.Dot(d, rgt);
                if (cw.k != 0f) along = Mathf.Abs(Vector2.Dot(d, t) + cw.k * across);
                if (along > halfAlong + r) continue;
                // right of a->b: the eMinus extent; left: ePlus
                float edge = across >= 0f ? e.PaveEdgeM(sMid, 1) : e.PaveEdgeM(sMid, -1);
                float out_ = Mathf.Abs(across) - edge;
                if (out_ > -r && out_ < 2.5f + r) return true;
            }
            return false;
        }

        /// <summary>A head on the side of the pole at <paramref name="pole"/>,
        /// facing the approach at a post-mounted head's height.</summary>
        static void PoleHead(Approach a, Vector2 pole, SignalTile st)
        {
            var face = new Vector3(-a.u.x, 0f, -a.u.y);
            var across = new Vector3(-face.z, 0f, face.x);
            float bottom = Mathf.Max(Ground(pole), a.roadY) + PostHeadBottomM;
            var p3 = new Vector3(pole.x, bottom + HeadH * 0.5f, pole.y);
            float off = PoleW * 0.5f + 0.1f + HeadD * 0.5f;
            // the two brackets from the pole to the housing's back
            for (int k = -1; k <= 1; k += 2)
                Box(p3 + Vector3.up * (k * HeadH * 0.3f) + face * (off * 0.5f), across * 0.03f, Vector3.up * 0.03f, face * (off * 0.5f), CellBlack, false);
            EmitHead(p3 + face * off, a, st);
        }

        /// <summary>A pedestal: a post-mounted three-section head at
        /// <paramref name="foot"/> facing the approach (its post and cast base on
        /// the atlas's metal, solid like the other poles).</summary>
        static void PostHead(Approach a, Vector2 foot, SignalTile st)
        {
            var face = new Vector3(-a.u.x, 0f, -a.u.y);
            var across = new Vector3(-face.z, 0f, face.x);
            float g = Ground(foot);
            float bottom = Mathf.Max(g, a.roadY) + PostHeadBottomM;
            float y0 = g - FootSinkM, y1 = bottom - 0.02f;
            Box(new Vector3(foot.x, (y0 + y1) * 0.5f, foot.y), across * (SigPostW * 0.5f), Vector3.up * ((y1 - y0) * 0.5f), face * (SigPostW * 0.5f), CellMetal, true);
            float b1 = g + SigBaseH;
            Box(new Vector3(foot.x, (y0 + b1) * 0.5f, foot.y), across * (SigBaseW * 0.5f), Vector3.up * ((b1 - y0) * 0.5f), face * (SigBaseW * 0.5f), CellMetal, true);
            // the slip fitter under the housing
            Box(new Vector3(foot.x, bottom - 0.05f, foot.y), across * 0.06f, Vector3.up * 0.05f, face * 0.06f, CellBlack, false);
            // (round 3e) its collider is the post and the base as they are drawn - not a signal
            // pole's 0.36 m box round a 0.115 m post, 12 cm of it in the air with no drawn face
            // (integration-1030b's drive audit: 690 CityPost colliders BARE, solids 124 -> 2884)
            st.postPoles.Add(st.poles.Count);
            st.poles.Add((new Vector3(foot.x, y0, foot.y), y1));
            float yaw = Mathf.Atan2(face.x, face.z) * Mathf.Rad2Deg;
            st.postBoxes.Add((new Vector3(foot.x, (y0 + y1) * 0.5f, foot.y), new Vector3(SigPostW + 0.04f, y1 - y0, SigPostW + 0.04f), yaw));
            st.postBoxes.Add((new Vector3(foot.x, (y0 + b1) * 0.5f, foot.y), new Vector3(SigBaseW + 0.02f, b1 - y0, SigBaseW + 0.02f), yaw));
            Claim(foot, SigBaseW * 0.5f);
            EmitHead(new Vector3(foot.x, bottom + HeadH * 0.5f, foot.y), a, st);
        }

        // ---- where a foot may stand ---------------------------------------

        const byte Hard = RoadsideOccupancy.Building | RoadsideOccupancy.Water | RoadsideOccupancy.Deck | RoadsideOccupancy.Other;

        static bool InTile(Vector2 p) => p.x >= tileMin.x && p.y >= tileMin.y && p.x < tileMax.x && p.y < tileMax.y;

        /// <summary>Clear of every lane (past the drawn pavement of every road
        /// near it by <paramref name="offM"/>), of buildings, lots and their
        /// driveways, water, decks, lamps and signs (the mask), and of every
        /// race run-off.</summary>
        static bool FootOk(Vector2 f, float offM, float r)
        {
            var map = mapNow;
            int tx = Mathf.FloorToInt(f.x / CityMeshes.TileSize), tz = Mathf.FloorToInt(f.y / CityMeshes.TileSize);
            var sm = RoadsideOccupancy.Static(map, trimsNow, buildingsNow, tx, tz);
            if ((sm.At(f) & Hard) != 0) return false;
            if (occNow != null && InTile(f) && (occNow.At(f) & Hard) != 0) return false;
            if (cornerInRunOff ? RaceRunOff.Inside(map, trimsNow, f, runOffLess) : RaceRunOff.Inside(map, trimsNow, f)) return false;
            if (PrimaryOn && CityRail.TrackWithin(f, SigTrackM + r)) return false;   // (MEDIANS-1222) no signal stands on a track (N Tryon at Orr: between the rails)
            float d = sm.RoadEdgeDistance(f, offM + r + 2f, out _, out _, out _);
            if (d < offM + r) return false;
            // ... and past the junction's own pavement: the fan, its curb
            // returns, a cluster's ring (2026-10-04, West Trade Street: a span
            // wire's pole stood out on the fan, in the travelled way)
            if (CityMeshes.FurnitureOffFans && CityMeshes.JunctionPavementDistance(map, trimsNow, f, offM + r) < offM + r) return false;
            // (MEDIANS-1225) ... and off the asphalt in front of a median's end, which neither of the two knows: CityMeshes.PoleFoot.cs
            if (CityMeshes.PoleFootOn && !OldFeet(furnishJ) && CityMeshes.FootOnRoad(map, trimsNow, f, r)) return false;
            if (CityMeshes.WsOnWalk(map, f, r)) return false;   // (12-26) nor on a sidewalk behind its planting strip
            // the ground not too far off the road's (no pole down a bank)
            return true;
        }

        static float Ground(Vector2 f) => CityMeshes.LatticeAt(mapNow, f.x, f.y);

        /// <summary>The heads tool: what stands on each foot of an approach's view (6 m short
        /// of its stop line to 55 m past, 1-14 m out from its pavement either side).</summary>
        static string WhyNoFoot(Junction j, int i)
        {
            var a = j.approaches[i];
            var sb = new System.Text.StringBuilder();
            float tNode = Vector2.Dot(mapNow.nodes[a.node] - a.at, a.u);
            sb.Append($"stop line ({a.at.x:0},{a.at.y:0}) u ({a.u.x:0.00},{a.u.y:0.00}), node {tNode:0} m past it, lanes {a.inL:0.0}..{a.inR:0.0}, left edge {LeftEdge(a):0.0}, uptown {j.uptown}; ");
            foreach (int side in new[] { 1, -1 })
            {
                float edgeLat = side > 0 ? a.inR + a.extraR : LeftEdge(a);
                var cnt = new int[8];
                string firstOk = null;
                for (float extra = 1f; extra <= 14f; extra += 1f)
                    for (float t = ViewNearM; t <= ViewFarM; t += 1.5f)
                    {
                        var f = a.at + a.Right * (edgeLat + side * (0.3f + extra)) + a.u * t;
                        int why = FootWhy(f, 1.0f, PoleW * 0.5f);
                        if (why == 7) { if (Mathf.Abs(Ground(f) - a.roadY) > 3f) why = 5; else if (OnCurbRamp(j, f, PoleW * 0.5f)) why = 6; }
                        cnt[why]++;
                        if (why == 7 && firstOk == null && (!PrimaryOn || t >= PrimaryM)) firstOk = $"({t:0} along, {extra:0} out at {f.x:0},{f.y:0})";
                    }
                sb.Append(side > 0 ? "RIGHT" : "LEFT").Append($" building/water/deck {cnt[0]}, lamp/sign/pole {cnt[1]}, race run-off {cnt[2]}, lane {cnt[3]}, junction pavement {cnt[4]}, ground {cnt[5]}, curb ramp {cnt[6]}, clear {cnt[7]}{(firstOk != null ? " first " + firstOk : "")}; ");
            }
            return sb.ToString();
        }

        /// <summary>(tools) "junction:approach" to draw as a map of allowed pole places: one row per 16 in out from the curb, one figure per 16 in along (FootWhy's, 6 a curb ramp, 7 free); right side first.</summary>
        public static HashSet<string> WhyAsk; public static List<string> WhyOut;
        static void WhyMap(Junction j, Approach a, int i)
        {
            foreach (int side in new[] { 1, -1 })
            {
                float edgeLat = side > 0 ? a.inR + a.extraR : LeftEdge(a);
                WhyOut.Add($"junction {j.id} approach {i} '{mapNow.edges[a.edge].name}' side {side}, stop line ({a.at.x:0.0},{a.at.y:0.0}), u ({a.u.x:0.000},{a.u.y:0.000}), edge {edgeLat:0.0}; along 10 to 50 m");
                for (float x = 1f + PoleW * 0.5f; x <= BackSpanM; x += 0.4f)
                {
                    var sb = new System.Text.StringBuilder(x.ToString("00.0") + " ");
                    for (float t = 10f; t <= 50f; t += 0.4f)
                    {
                        var f = a.at + a.Right * (edgeLat + side * (0.3f + x)) + a.u * t; cornerInRunOff = true; int w = FootWhy(f, 1.0f, PoleW * 0.5f); bool ok = FootOk(f, 1.0f, PoleW * 0.5f); cornerInRunOff = false;
                        if (w == 7) w = !ok ? 9 : Mathf.Abs(Ground(f) - a.roadY) > 3f ? 5 : OnCurbRamp(j, f, PoleW * 0.5f) ? 6 : 7; sb.Append(w);
                    }
                    WhyOut.Add(sb.ToString());
                }
            }
        }

        /// <summary>FootOk's tests one by one: 0 building / water / deck, 1 lamp / sign /
        /// another pole, 2 a race run-off, 3 a lane, 4 the junction's pavement, 7 clear.</summary>
        static int FootWhy(Vector2 f, float offM, float r)
        {
            var map = mapNow;
            const byte Solid = RoadsideOccupancy.Building | RoadsideOccupancy.Water | RoadsideOccupancy.Deck;
            int tx = Mathf.FloorToInt(f.x / CityMeshes.TileSize), tz = Mathf.FloorToInt(f.y / CityMeshes.TileSize);
            var sm = RoadsideOccupancy.Static(map, trimsNow, buildingsNow, tx, tz);
            int m = sm.At(f);
            if (occNow != null && InTile(f)) m |= occNow.At(f);
            if ((m & Solid) != 0) return 0;
            if ((m & RoadsideOccupancy.Other) != 0) return 1;
            if (PrimaryOn && (CityMeshes.InsideI277(f) || CityMeshes.PpZoneAt(f)) ? RaceRunOff.Inside(map, trimsNow, f, RunOffLessM) : RaceRunOff.Inside(map, trimsNow, f)) return 2;
            float d = sm.RoadEdgeDistance(f, offM + r + 2f, out _, out _, out _);
            if (d < offM + r) return 3;
            if (CityMeshes.FurnitureOffFans && CityMeshes.JunctionPavementDistance(map, trimsNow, f, offM + r) < offM + r) return 4;
            if (CityMeshes.PoleFootOn && !OldFeet(furnishJ) && CityMeshes.FootOnRoad(map, trimsNow, f, r)) return 4;
            return 7;
        }

        static void Claim(Vector2 f, float r)
        {
            if (occNow != null) occNow.MarkDisc(f, r + RoadsideOccupancy.CellPadM, RoadsideOccupancy.Other);
        }

        // ---- STOP ---------------------------------------------------------

        static readonly float[] StopOut = { 0.9f, 1.4f, 2.0f, 2.8f };
        static readonly float[] StopAlong = { 0f, -1f, -2.5f, 0.8f, -4f };

        static bool PlaceStop(Approach a, out Stop s)
        {
            s = default;
            var r = a.Right;
            for (int lawn = CityMeshes.WalkStripOn ? 1 : 0; lawn >= 0; lawn--)   // (12-26) first in the planting strip
            foreach (float o in StopOut)
                foreach (float t in StopAlong)
                {
                    var f = a.at + r * (a.inR + a.extraR + 0.3f + o) + a.u * t;
                    if (lawn == 1 && !CityMeshes.LawnAt(f.x, f.y)) continue;
                    if (!FootOk(f, 0.6f, 0.3f)) continue;
                    float g = Ground(f);
                    if (Mathf.Abs(g - a.roadY) > 2.5f) continue;
                    Claim(f, 0.6f);
                    s = new Stop { foot = new Vector3(f.x, g, f.y), face = -a.u, edge = a.edge };
                    return true;
                }
            return false;
        }

        static void EmitStopSign(Stop s, Approach a)
        {
            var face = new Vector3(s.face.x, 0f, s.face.y);
            var across = new Vector3(-s.face.y, 0f, s.face.x);
            float cy = Mathf.Max(a.roadY, s.foot.y) + SignBottomM + SignM * 0.5f;
            var post = new Vector3(s.foot.x, 0f, s.foot.z);
            float y0 = s.foot.y - FootSinkM, y1 = cy + SignM * 0.4f;
            Box(new Vector3(post.x, (y0 + y1) * 0.5f, post.z), across * (PostW * 0.5f), Vector3.up * ((y1 - y0) * 0.5f), face * (PostW * 0.5f), CellMetal, true);
            var c = new Vector3(post.x, cy, post.z) + face * (PostW * 0.5f + 0.02f);
            Octagon(c, face, across, SignM, CellStop, true);
            Octagon(c - face * 0.012f, -face, -across, SignM, CellMetal, false);
        }

        /// <summary>A flat-topped octagon <paramref name="flat"/> across its
        /// flats, facing <paramref name="n"/>; the sign's own texture spans the
        /// cell (<paramref name="face"/>) or its metal tiles in metres.</summary>
        static void Octagon(Vector3 c, Vector3 n, Vector3 right, float flat, Color32 cell, bool face)
        {
            int i0 = vs.Count;
            float R = flat * 0.5f / Mathf.Cos(22.5f * Mathf.Deg2Rad);
            vs.Add(c); ns.Add(n); cols.Add(cell); uvs.Add(face ? new Vector2(0.5f, 0.5f) : new Vector2(0.4f, 0.4f)); wire.Add(Vector2.zero);
            for (int k = 0; k < 8; k++)
            {
                float ang = (22.5f + 45f * k) * Mathf.Deg2Rad;
                float x = Mathf.Cos(ang) * R, y = Mathf.Sin(ang) * R;
                vs.Add(c + right * x + Vector3.up * y); ns.Add(n); cols.Add(cell); wire.Add(Vector2.zero);
                uvs.Add(face ? new Vector2(0.5f + x / flat * 0.996f, 0.5f + y / flat * 0.996f) : new Vector2(0.4f + x, 0.4f + y));
            }
            for (int k = 0; k < 8; k++)
            {
                int a = i0 + 1 + k, b = i0 + 1 + (k + 1) % 8;
                if (Vector3.Dot(Vector3.Cross(vs[a] - vs[i0], vs[b] - vs[i0]), n) > 0f) { tris.Add(i0); tris.Add(a); tris.Add(b); }
                else { tris.Add(i0); tris.Add(b); tris.Add(a); }
            }
        }

        // ---- the stop bar ---------------------------------------------------

        static void StopBar(Approach a)
        {
            if (CityMeshes.SpPaintsBar(mapNow, a.node, a.edge, a.sStop)) return;   // (ROADSALL) cut into the patch's own sheet (SpStopBars): a second bar over it showed in two tones where the sheet rises through it
            if (!CityMeshes.OpBar(mapNow, a, ref a.inL, ref a.inR)) return;   // (MEDIANS 145) CityMeshes.OnePaint.cs
            var r = a.Right;
            float y = a.roadY + 0.03f;
            float w = a.inR - a.inL;
            int n = Mathf.Max(1, Mathf.CeilToInt(CityMeshes.LineFix4On ? w : w / 2f));   // (ROADSALL-61: in metres, so that it follows the pavement below)
            var u3 = new Vector3(a.u.x, 0f, a.u.y);
            // DOT-1: the bar's width by class, its near (junction) edge where today's is
            float bw = DotBarW(a), c0 = 0.5f * (BarM - bw);
            int i0 = vs.Count;
            for (int k = 0; k <= n; k++)
            {
                float o = a.inL + w * k / n;
                var p = a.at + r * o;
                for (int s = 0; s < 2; s++)
                {
                    var q = new Vector3(p.x, y, p.y) + u3 * (c0 + (s == 0 ? -0.5f : 0.5f) * bw);
                    if (CityMeshes.MouthPlanOn && CityMeshes.MpFanY(mapNow, trimsNow, a.node, new Vector2(q.x, q.z), out float fanY)) q.y = fanY + 0.03f;   // (a bar in front of the arm's mouth lies on the junction's paving)
                    if (CityMeshes.LineFix4On) { float top = DotPaveY(mapNow, new Vector2(q.x, q.z), a.roadY) + 0.01f; if (top > q.y && top < q.y + 0.4f) q.y = top; }   // (ROADSALL-61: the other half's carriageway lies over this one's edge and stood over the bar: n7842)
                    vs.Add(q); ns.Add(Vector3.up); cols.Add(CellPaint); wire.Add(Vector2.zero);
                    uvs.Add(new Vector2(o, s * bw));
                }
            }
            for (int k = 0; k < n; k++)
            {
                int A = i0 + k * 2, B = A + 1, C = A + 3, D = A + 2;
                // facing up: (A, B, C) with B toward +u and C across
                if (Vector3.Dot(Vector3.Cross(vs[B] - vs[A], vs[C] - vs[A]), Vector3.up) > 0f)
                { tris.Add(A); tris.Add(B); tris.Add(C); tris.Add(A); tris.Add(C); tris.Add(D); }
                else
                { tris.Add(A); tris.Add(C); tris.Add(B); tris.Add(A); tris.Add(D); tris.Add(C); }
            }
        }

        // ---- signals ---------------------------------------------------------

        /// <summary>The approach's far-right corner: along the line just
        /// outside its right pavement edge, on across the junction, the first
        /// clear spot past its node.</summary>
        static bool FarCorner(Junction j, Approach a, out Vector2 foot)
        {
            foot = default;
            var r = a.Right;
            var node = mapNow.nodes[a.node];
            float t0 = Vector2.Dot(node - a.at, a.u) + 2f, tEnd = t0 + 40f;
            for (int pass = PrimaryFirst(t0) ? 0 : 1; pass < 2; pass++)
            for (float extra = 1.2f; extra <= 4.8f; extra += 1.2f)
                for (float t = pass == 0 ? PrimaryM : t0; t <= tEnd && (!HeadsEvery || cornerAny || t <= ViewFarM); t += 1.5f)
                {
                    var f = a.at + r * (a.inR + a.extraR + 0.3f + extra) + a.u * t;
                    if (!FootOk(f, 1.0f, PoleW * 0.5f)) continue;
                    if (Mathf.Abs(Ground(f) - a.roadY) > 3f) continue;
                    foot = f;
                    return true;
                }
            return false;
        }

        /// <summary>Plan positions of up to three heads over an approach's
        /// inbound lanes, as lateral offsets right of its line.</summary>
        /// <summary>The heads a wire from A to B hangs over approach a's lanes (added to
        /// <paramref name="hangs"/> when it is given): where each lane offset crosses it.</summary>
        static int WireHangs(Approach a, Vector2 A, Vector2 B, List<(Vector2 p, float t, int app)> hangs, int q, bool viewOnly)
        {
            LaneOffsets(a, laneScratch);
            int got = 0;
            foreach (float o in laneScratch)
            {
                var p0 = a.at + a.Right * o;
                if (!Cross(p0, a.u, A, B, out float along, out float t)) continue;
                if (along < 1f || t < 0.08f || t > 0.92f) continue;
                if (viewOnly && (!InCone(a, Vector2.Lerp(A, B, t)) || PrimaryOn && AlongOf(a, Vector2.Lerp(A, B, t)) < SeenM(a))) continue;
                hangs?.Add((Vector2.Lerp(A, B, t), t, q));
                got++;
            }
            return got;
        }

        /// <summary>LaneOffsets as before round 3 (one lane: one face).</summary>
        static bool basicOffsets;

        static void LaneOffsets(Approach a, List<float> into)
        {
            into.Clear();
            int n = a.lanesIn;
            float w = (a.inR - a.inL) / n;
            // round 3: one lane's approach shows TWO faces, 2.4 m (8 ft) apart
            // either side of its middle (MUTCD: two for the through movement)
            if (HeadsEvery && !basicOffsets && n <= 1)
            {
                float m = (a.inL + a.inR) * 0.5f;
                into.Add(m - 1.2f); into.Add(m + 1.2f);
                return;
            }
            if (n <= 3) for (int k = 0; k < n; k++) into.Add(a.inL + w * (k + 0.5f));
            else { into.Add(a.inL + w * 0.5f); into.Add(a.inL + w * (n * 0.5f)); into.Add(a.inR - w * 0.5f); }
        }
        static readonly List<float> laneScratch = new List<float>(4);

        /// <summary>A mast arm from <paramref name="foot"/> out over the inbound
        /// lanes: from the right of them (<paramref name="side"/> 1, the far-right
        /// corner) or their left (-1, round 3's far-left corner).</summary>
        static bool MastArm(Junction j, Approach a, Vector2 foot, SignalTile st, int side)
        {
            var r = a.Right * side;
            float latF = Vector2.Dot(foot - a.at, r);
            LaneOffsets(a, laneScratch);
            float armY = j.roadY + HeadClearM + HeadH + 0.2f;
            float g = Ground(foot);
            var heads = new List<Vector2>(3);
            float reach = 0f, most = CityMeshes.PpZoneAt(a.at) ? ReadArmM : MaxArmM;   // (12-28) at a place read off the photo the arm reaches every lane (North Tryon at 8th: one head for two lanes)
            foreach (float o0 in laneScratch)
            {
                float o = o0 * side;
                float d = latF - o;
                if (d < 0.8f || d > most - 0.3f) continue;
                heads.Add(foot - r * d);
                reach = Mathf.Max(reach, d);
            }
            if (heads.Count == 0) return false;
            Claim(foot, PoleW);
            if (furnishJ != null) jPoles.Add(foot);
            float top = armY + 0.6f;
            var f3 = new Vector3(foot.x, g - FootSinkM, foot.y);
            var u3 = new Vector3(a.u.x, 0f, a.u.y); var r3 = new Vector3(r.x, 0f, r.y);
            Box(new Vector3(foot.x, (f3.y + top) * 0.5f, foot.y), r3 * (PoleW * 0.5f), Vector3.up * ((top - f3.y) * 0.5f), u3 * (PoleW * 0.5f), CellMetal, true);
            st.poles.Add((f3, top));
            // the arm, out over the lanes
            float armL = reach + 0.4f;
            var armMid = new Vector3(foot.x, armY, foot.y) - r3 * (armL * 0.5f);
            Box(armMid, r3 * (armL * 0.5f), Vector3.up * (ArmW * 0.5f), u3 * (ArmW * 0.5f), CellMetal, false);
            foreach (var h in heads)
            {
                var hc = new Vector3(h.x, armY - ArmW * 0.5f - 0.08f - HeadH * 0.5f, h.y);
                Box(new Vector3(h.x, armY - ArmW * 0.5f - 0.04f, h.y), r3 * 0.03f, Vector3.up * 0.05f, u3 * 0.03f, CellBlack, true);
                EmitHead(hc, a, st);
            }
            return true;
        }

        /// <summary>A span wire between the far-right corners of an opposing
        /// pair, a head hung over each inbound lane of every approach where
        /// its line crosses the wire. False (nothing emitted) where no pair
        /// strings one that every approach can hang a head from.</summary>
        static bool SpanWire(Junction j, Vector2?[] corner, SignalTile st, bool[] want = null)
        {
            int n = j.approaches.Count;
            for (int i = 0; i < n; i++)
                for (int k = i + 1; k < n; k++)
                {
                    if (corner[i] == null || corner[k] == null) continue;
                    if (Vector2.Dot(j.approaches[i].u, j.approaches[k].u) > -0.85f) continue;
                    Vector2 A = corner[i].Value, B = corner[k].Value;
                    float span = Vector2.Distance(A, B);
                    if (span < 10f || span > 70f) continue;
                    // every approach must hang at least one head from it (round 3's
                    // set-back wire: the wanted ones only, in their view, one at least)
                    var hangs = new List<(Vector2 p, float t, int app)>();
                    bool all = true;
                    int wanted = 0;
                    for (int q = 0; q < n && all; q++)
                    {
                        var a = j.approaches[q];
                        if (want != null && !want[q]) continue;
                        int got = WireHangs(a, A, B, hangs, q, want != null);
                        // round 3c: a junction's own wire is taken as before round 3 - where
                        // every approach hangs a head from the lanes it had then; a one-lane
                        // approach's two faces ride on a wire taken so, never make one
                        // (junction 214 traded a mast arm's three heads for a wire's two)
                        if (want == null && HeadsEvery)
                        {
                            basicOffsets = true;
                            int got0 = WireHangs(a, A, B, got == 0 ? hangs : null, q, false);
                            basicOffsets = false;
                            if (got0 == 0) got = 0;
                            else if (got == 0) got = got0;
                        }
                        if (got == 0 && want == null) all = false;
                        if (got > 0) wanted++;
                    }
                    if (!all || wanted == 0) continue;

                    float sag = 0.025f * span;
                    float attach = j.roadY + HeadClearM + HeadH + 0.35f + sag + 0.2f;
                    float top = attach + 0.45f;
                    if (want == null && HeadsEvery && CityMeshes.PoleFootOn && furnishJ != null)
                    {
                        // (MEDIANS-1225) counted now, drawn when the junction is through: an approach that gets a wire of its own takes its heads off this one (CitySignals.OwnWire.cs)
                        cornerNow = new CornerWire { A = A, B = B, sag = sag, attach = attach, top = top, hangs = hangs }; foreach (var h in hangs) CountHead(h.p, j.approaches[h.app]);
                        Claim(A, PoleW); Claim(B, PoleW); jPoles.Add(A); jPoles.Add(B); return true;
                    }
                    foreach (var P in new[] { A, B })
                    {
                        float g = Ground(P);
                        var f3 = new Vector3(P.x, g - FootSinkM, P.y);
                        WirePole(P, f3.y, top);
                        st.poles.Add((f3, top));
                        Claim(P, PoleW);
                    }
                    var wa = new Vector3(A.x, attach, A.y); var wb = new Vector3(B.x, attach, B.y);
                    Wire(wa, wb, sag, 0.012f);
                    foreach (var h in hangs)
                    {
                        var a = j.approaches[h.app];
                        var onWire = Vector3.Lerp(wa, wb, h.t) + Vector3.down * (4f * sag * h.t * (1f - h.t));
                        float hangTop = onWire.y - 0.02f, headTop = onWire.y - 0.3f;
                        Box(new Vector3(onWire.x, (hangTop + headTop) * 0.5f, onWire.z), Vector3.right * 0.02f, Vector3.up * ((hangTop - headTop) * 0.5f), Vector3.forward * 0.02f, CellBlack, true);
                        EmitHead(new Vector3(onWire.x, headTop - HeadH * 0.5f, onWire.z), a, st);
                    }
                    if (furnishJ != null) { jPoles.Add(A); jPoles.Add(B); if (CityMeshes.PoleFootOn) jWires.Add((A, B, 1)); LogWire(j, want == null ? "corner" : "back", A, B, hangs);
                        // (MEDIANS-1225) the corner wire showed these approaches nothing 40 ft past the line; its faces for them would hang in front of the new ones
                        if (CityMeshes.PoleFootOn && want != null) for (int q = 0; q < n; q++) if (want[q] && hangs.Exists(h => h.app == q)) OffCorner(j, q, false); }
                    return true;
                }
            return false;
        }

        /// <summary>Where the line p0 + u*along crosses the segment A..B
        /// (t along it); false if parallel.</summary>
        static bool Cross(Vector2 p0, Vector2 u, Vector2 A, Vector2 B, out float along, out float t)
        {
            var d = B - A;
            float den = u.x * d.y - u.y * d.x;
            along = t = 0f;
            if (Mathf.Abs(den) < 1e-4f) return false;
            var w = A - p0;
            along = (w.x * d.y - w.y * d.x) / den;
            t = (w.x * u.y - w.y * u.x) / den;
            return true;
        }

        /// <summary>A three-section head at <paramref name="c"/> facing the
        /// approach's traffic: housing, backplate and visors on the atlas,
        /// the three lenses on the lamp mesh, a halo in front of each.</summary>
        static void EmitHead(Vector3 c, Approach a, SignalTile st)
        {
            if (!headCounted) CountHead(new Vector2(c.x, c.z), a);
            HeadOut(c, a, st);
        }
        /// <summary>The head census: one more for its approach, and whether its driver sees it.</summary>
        static void CountHead(Vector2 c2, Approach a)
        {
            if (furnishJ != null)
                for (int q = 0; q < furnishJ.approaches.Count; q++)
                    if (furnishJ.approaches[q].edge == a.edge && furnishJ.approaches[q].node == a.node)
                    {
                        furnishHeads[q]++; furnishHow[q] |= howNow;
                        if (InCone(a, c2))
                        {
                            float along = Vector2.Dot(c2 - a.at, a.u); if (!PrimaryOn || along >= SeenM(a)) furnishView[q]++;
                            if (along < 4f) furnishNear[q] = true;
                            else furnishFar[q] = Mathf.Min(furnishFar[q], along);
                        }
                        break;
                    }
        }
        static void HeadOut(Vector3 c, Approach a, SignalTile st)
        {
            var face = new Vector3(-a.u.x, 0f, -a.u.y);            // toward the drivers
            var across = new Vector3(-face.z, 0f, face.x);
            Box(c, across * (HeadW * 0.5f), Vector3.up * (HeadH * 0.5f), face * (HeadD * 0.5f), CellBlack, false);
            // the backplate
            Box(c - face * (HeadD * 0.5f + 0.015f), across * (PlateW * 0.5f), Vector3.up * (PlateH * 0.5f), face * 0.015f, CellBlack, false);
            for (int k = 0; k < 3; k++)
            {
                // red on top, yellow, green at the bottom
                float dy = (1 - k) * LensStep;
                var lc = c + Vector3.up * dy + face * (HeadD * 0.5f + 0.012f);
                // its visor
                Box(c + Vector3.up * (dy + LensM * 0.5f + 0.02f) + face * (HeadD * 0.5f + 0.09f), across * (LensM * 0.6f), Vector3.up * 0.015f, face * 0.09f, CellBlack, true);
                LensQuad(lc, face, across, a.channel, k);
                haloCentres.Add(lc + face * 0.08f);
                haloLens.Add((ushort)(a.channel << 2 | LensCode(k)));
                haloYaw.Add(Mathf.Atan2(face.x, face.z));
            }
            st.heads.Add(new Head { pos = c, face = new Vector2(face.x, face.z), group = a.group, channel = a.channel });
        }

        /// <summary>The texture column of lens k (0 top = red, 1 yellow, 2 green).</summary>
        static int LensCode(int k) => k == 0 ? (int)Aspect.Red : k == 1 ? (int)Aspect.Yellow : (int)Aspect.Green;

        static void LensQuad(Vector3 c, Vector3 n, Vector3 across, int channel, int k)
        {
            var uv = new Vector2((LensCode(k) + 0.5f) / 4f, (channel + 0.5f) / LampRows);
            var u = across * (LensM * 0.5f); var v = Vector3.up * (LensM * 0.5f);
            int i = lv.Count;
            lv.Add(c - u - v); lv.Add(c - u + v); lv.Add(c + u + v); lv.Add(c + u - v);
            for (int q = 0; q < 4; q++) { ln.Add(n); luv.Add(uv); }
            if (Vector3.Dot(Vector3.Cross(lv[i + 1] - lv[i], lv[i + 2] - lv[i]), n) > 0f)
            { lt.Add(i); lt.Add(i + 1); lt.Add(i + 2); lt.Add(i); lt.Add(i + 2); lt.Add(i + 3); }
            else
            { lt.Add(i); lt.Add(i + 2); lt.Add(i + 1); lt.Add(i); lt.Add(i + 3); lt.Add(i + 2); }
        }

        // ==================================================================
        //  THE MESHES (world space here; End moves them to the tile's origin)
        // ==================================================================

        static readonly List<Vector3> vs = new List<Vector3>(2048), ns = new List<Vector3>(2048);
        static readonly List<Vector2> uvs = new List<Vector2>(2048), wire = new List<Vector2>(2048);
        static readonly List<Color32> cols = new List<Color32>(2048);
        static readonly List<int> tris = new List<int>(4096);
        static readonly List<Vector3> lv = new List<Vector3>(512), ln = new List<Vector3>(512);
        static readonly List<Vector2> luv = new List<Vector2>(512);
        static readonly List<int> lt = new List<int>(768);
        static readonly List<Vector3> haloCentres = new List<Vector3>(256);
        static readonly List<ushort> haloLens = new List<ushort>(256);
        static readonly List<float> haloYaw = new List<float>(256);

        static void Begin()
        {
            vs.Clear(); ns.Clear(); uvs.Clear(); wire.Clear(); cols.Clear(); tris.Clear();
            lv.Clear(); ln.Clear(); luv.Clear(); lt.Clear(); haloCentres.Clear(); haloLens.Clear(); haloYaw.Clear();
        }

        static Mesh End(Vector3 origin, string name)
        {
            if (vs.Count == 0) return null;
            CityMeshes.PpSignals(vs, cols, tris);   // (PAINTPLAN) where the paint is the photo's, none of ours
            for (int i = 0; i < vs.Count; i++) vs[i] -= origin;
            var m = new Mesh { name = name };
            if (vs.Count > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            m.SetVertices(vs); m.SetNormals(ns); m.SetUVs(0, uvs); m.SetUVs(1, wire); m.SetColors(cols);
            m.SetTriangles(tris, 0, false);
            m.RecalculateBounds();
            var b = m.bounds; b.Expand(2f); m.bounds = b;   // a span wire is stood up in the shader
            return m;
        }

        static Mesh EndLamps(Vector3 origin)
        {
            if (lv.Count == 0) return null;
            for (int i = 0; i < lv.Count; i++) lv[i] -= origin;
            var m = new Mesh { name = "signalLenses" };
            m.SetVertices(lv); m.SetNormals(ln); m.SetUVs(0, luv);
            var white = new Color32[lv.Count];
            for (int i = 0; i < white.Length; i++) white[i] = new Color32(255, 255, 255, 255);
            m.colors32 = white;
            m.SetTriangles(lt, 0, false);
            m.RecalculateBounds();
            return m;
        }

        static Mesh EndHalos(Vector3 origin, out ushort[] codes)
        {
            codes = null;
            if (haloCentres.Count == 0) return null;
            var local = new List<Vector3>(haloCentres.Count);
            foreach (var c in haloCentres) local.Add(c - origin);
            var m = NightGlow.BuildHaloMesh(local, 1f);
            m.name = "signalHalos";
            // each halo faces its lens's way (PSX/Halo: uv1.y = 10 + yaw):
            // nothing glows out of the back of a head
            var uv1 = new Vector2[m.vertexCount];
            for (int i = 0; i < haloYaw.Count; i++)
                uv1[i * 4] = uv1[i * 4 + 1] = uv1[i * 4 + 2] = uv1[i * 4 + 3] = new Vector2(1f, 10f + haloYaw[i]);
            m.uv2 = uv1;
            codes = haloLens.ToArray();
            return m;
        }

        /// <summary>One face of a box: centre, outward normal and the two half
        /// axes across it; UVs in metres, wrapped in the cell.</summary>
        static void Face(Vector3 c, Vector3 n, Vector3 u, Vector3 v, Color32 cell)
        {
            int i = vs.Count;
            vs.Add(c - u - v); vs.Add(c - u + v); vs.Add(c + u + v); vs.Add(c + u - v);
            for (int k = 0; k < 4; k++) { ns.Add(n); cols.Add(cell); wire.Add(Vector2.zero); }
            float lu = 2f * u.magnitude, lvv = 2f * v.magnitude;
            uvs.Add(new Vector2(0f, 0f)); uvs.Add(new Vector2(0f, lvv)); uvs.Add(new Vector2(lu, lvv)); uvs.Add(new Vector2(lu, 0f));
            if (Vector3.Dot(Vector3.Cross(vs[i + 1] - vs[i], vs[i + 2] - vs[i]), n) > 0f)
            { tris.Add(i); tris.Add(i + 1); tris.Add(i + 2); tris.Add(i); tris.Add(i + 2); tris.Add(i + 3); }
            else
            { tris.Add(i); tris.Add(i + 2); tris.Add(i + 1); tris.Add(i); tris.Add(i + 3); tris.Add(i + 2); }
        }

        static void Box(Vector3 c, Vector3 ax, Vector3 ay, Vector3 az, Color32 cell, bool noBottom)
        {
            Face(c + ax, ax.normalized, az, ay, cell);
            Face(c - ax, -ax.normalized, az, ay, cell);
            Face(c + az, az.normalized, ax, ay, cell);
            Face(c - az, -az.normalized, ax, ay, cell);
            Face(c + ay, Vector3.up, ax, az, cell);
            if (!noBottom) Face(c - ay, Vector3.down, ax, az, cell);
        }

        const int WireSegments = 8;

        /// <summary>A wire from a to b sagging <paramref name="sag"/> at its
        /// middle, drawn as CityPoles draws its wires (PSX_FURNITURE stands the
        /// ribbon up square to the eye, a pixel wide at least).</summary>
        static void Wire(Vector3 a, Vector3 b, float sag, float halfW)
        {
            int start = vs.Count;
            if ((b - a).sqrMagnitude < 1e-4f) return;
            for (int i = 0; i <= WireSegments; i++)
            {
                float t = i / (float)WireSegments;
                var q = Vector3.Lerp(a, b, t) + Vector3.down * (4f * sag * t * (1f - t));
                var tan = ((b - a) + Vector3.down * (4f * sag * (1f - 2f * t))).normalized;
                for (int s = -1; s <= 1; s += 2)
                {
                    vs.Add(q); ns.Add(tan); cols.Add(CellBlack); uvs.Add(new Vector2(t, s > 0 ? 1f : 0f));
                    wire.Add(new Vector2(s, halfW));
                }
            }
            for (int i = 0; i < WireSegments; i++)
            {
                int A = start + i * 2, B = A + 1, C = A + 3, D = A + 2;
                tris.Add(A); tris.Add(B); tris.Add(C);
                tris.Add(A); tris.Add(C); tris.Add(D);
            }
        }

        // ==================================================================
        //  STANDING IT UP (CityWorld.PlantTrees)
        // ==================================================================

        /// <summary>
        /// Stand a tile's junction furniture up under its root: the static
        /// mesh on the kit's signal atlas, the lenses on the shared lamp
        /// material, the halos (lit after dark, by the clock), and a box up
        /// every signal pole on a Solid-layer object named
        /// <see cref="CitySigns.PostName"/> (the audits know the name: a pole
        /// beside a road is neither a barrier nor in a lane). None casts into
        /// the sun map. Returns the meshes, for the tile to free.
        /// </summary>
        public static List<Mesh> Attach(GameObject root, SignalTile st)
        {
            var meshes = new List<Mesh>(3);
            if (st == null) return meshes;
            void Draw(string name, Mesh m, Material mat, bool on)
            {
                var g = new GameObject(name);
                g.transform.SetParent(root.transform, false);
                g.AddComponent<MeshFilter>().sharedMesh = m;
                var mr = g.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                mr.enabled = mat != null && on;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                mr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                mr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
                SunShadows.Exclude(g);
                meshes.Add(m);
                if (name == "SignalHalos" && mat != null)
                {
                    var hc = new HashSet<int>();
                    if (st.haloLens != null) foreach (var code in st.haloLens) hc.Add(code >> 2);
                    var h = new HaloSet { mesh = m, r = mr, lens = st.haloLens, chans = new List<int>(hc).ToArray(), cols = new Color32[m.vertexCount] };
                    halos.Add(h);
                    if (NightGlow.On) Recolour(h);
                }
            }
            if (st.mesh != null) Draw("JunctionFurniture", st.mesh, StaticMaterial(), true);
            if (st.lamps != null) Draw("SignalLenses", st.lamps, LampMaterial(), true);
            if (st.halos != null) Draw("SignalHalos", st.halos, HaloMaterial(), NightGlow.On);
            if (st.poles.Count > 0)
            {
                var c = new GameObject(CitySigns.PostName) { layer = CityWorld.SolidLayer };
                c.transform.SetParent(root.transform, false);
                var origin = root.transform.position;
                for (int i = 0; i < st.poles.Count; i++)
                {
                    if (st.postPoles.Contains(i)) continue;   // a pedestal: its own boxes below
                    var (foot, top) = st.poles[i];
                    var bc = c.AddComponent<BoxCollider>();
                    bc.center = new Vector3(foot.x, (foot.y + top) * 0.5f, foot.z) - origin;
                    bc.size = new Vector3(PoleColliderW, top - foot.y, PoleColliderW);
                }
                // round 3e: each pedestal's post and base, turned as they are drawn
                foreach (var (centre, size, yaw) in st.postBoxes)
                {
                    var g = new GameObject(CitySigns.PostName) { layer = CityWorld.SolidLayer };
                    g.transform.SetParent(c.transform, false);
                    g.transform.position = centre;
                    g.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
                    g.AddComponent<BoxCollider>().size = size;
                }
            }
            return meshes;
        }

        static float Hash01(int x, int y, int salt)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + salt * 2246822519) + 1442695041u;
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xFFFFFF) / 16777215f;
            }
        }
    }
}
