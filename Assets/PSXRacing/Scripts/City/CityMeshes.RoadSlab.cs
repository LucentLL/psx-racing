using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    public static partial class CityMeshes
    {
        // =====================================================================
        //  THE ROAD SLAB (owner 2026-11-11, North Graham Street: "I see through
        //  gaps in the road at every intersection ... I asked for roads to have
        //  real thickness, not be a single pixel layer"). The roads are one-
        //  sided sheets, and a junction's fan stands FanProudM (12 mm) over the
        //  ribbons that end at its mouths. The step between a ribbon's end row
        //  and the fan's mouth edge had nothing in it: driving toward a junction
        //  the eye looked through a 12 mm slot under the fan onto the lattice
        //  10 cm down (pale dirt), a hairline right across the road a car length
        //  ahead. Two sheets meeting at one height with vertices that do not
        //  coincide (a T-junction in the triangles) leave pixel cracks the same
        //  way. The closing pass (Skirts) closed only edges standing SkirtMinM
        //  over the lattice, and none where pavement carries on past.
        //
        //  Every open edge of a paved sheet (the ribbons, the fans, the decks'
        //  concrete, lots in the fans' slot) now carries, in its own bucket and
        //  so its own material and draw call:
        //   - a FACE straight down from the edge to under whatever lies beside
        //     it lower (the fan's step onto the ribbon; a verge 2 cm under; the
        //     land), tucked SlabTuckM under it: the slab's edge;
        //   - where pavement past it stands level with it or higher (a JOIN), a
        //     face JoinFaceM deep: the two sheets' faces look at each other
        //     across the crack, so a ray through it lands on asphalt.
        //     (A sloping tongue under the pavement past was tried first: it
        //     started level with that pavement and z-fought it.)
        //  Both are drawn with the road's own up normal and the edge's own UV,
        //  so what shows of them shades as the road beside them. A face stands
        //  4 mm in under its sheet's edge, its top a millimetre under it
        //  (never in one depth with the sheet across the join).
        //  The collider: a face lies in the plane under the sheet's edge, the
        //  step a car met there already; a tongue lies under the pavement past
        //  (or, within RiserMinM, a 2 mm wedge over it).
        //  PSX_CITY_ROADSLAB=0: neither (the picture as it was).
        // =====================================================================

        /// <summary>PSX_CITY_ROADSLAB=0: no slab faces or tongues. Settable
        /// (the before/after shots flip it and rebuild the tiles).</summary>
        public static bool RoadSlabOn = System.Environment.GetEnvironmentVariable("PSX_CITY_ROADSLAB") != "0";
        /// <summary>Pavement past an edge within this of its height (or
        /// higher, to <see cref="SeamHiM"/>) is a join: a tongue goes under it.
        /// Lower than this, the edge is a step: a face goes down past it.</summary>
        const float RiserMinM = 0.002f;
        const float SeamHiM = 0.10f;
        /// <summary>How far under the land or pavement beside a face reaches.</summary>
        const float SlabTuckM = 0.03f;
        /// <summary>A face no deeper than this; deeper drops are the closing
        /// pass's (its retaining faces, fascias, foreslopes).</summary>
        const float SlabMaxM = 0.6f;
        /// <summary>(ROADS-3B, PSX_CITY_PAVEDEPTH) to 1.2 m: a ribbon on a bank 0.45-0.65 m over the land whose closing
        /// face was not laid (the closing pass found a road under its reach) had neither face (see-under).</summary>
        static float SlabMax => slabPd ? 1.2f : SlabMaxM;
        /// <summary>(ROADS-3C) PSX_CITY_PAVEDEPTH for the edge in hand: off on a lot's or an aisle's own edge, which stays as PC134 drew it.</summary>
        static bool slabPd;
        /// <summary>The tongue: out under the pavement past, falling 1 in 12;
        /// the short one where that pavement is narrower than the long one.</summary>
        const float TongueRunM = 0.25f, TongueShortM = 0.08f, TongueFall = 1f / 12f;
        /// <summary>How deep a join's face reaches under the lower of its two corners.</summary>
        const float JoinFaceM = 0.03f;

        /// <summary>The tile's last build: tongues and faces laid, metres, triangles, ms.</summary>
        public static int slabTongues, slabFaces, slabTris; public static float slabTongueM, slabFaceM; public static double slabMs;
        /// <summary>Pieces the closing pass decided (a face, fascia, foreslope,
        /// or a road under): the slab leaves those alone (plan key of the piece's middle).</summary>
        static readonly HashSet<long> slabTaken = new HashSet<long>();
        /// <summary>The slab's vertices per bucket (their normals are set up
        /// after the roads mesh's normals are made), for the build in <see cref="slabFor"/>.</summary>
        static readonly Dictionary<Bucket, List<int>> slabVerts = new Dictionary<Bucket, List<int>>();
        static TileMeshes slabFor;

        static void SlabMark(Bucket bk, int v0)
        {
            if (!slabVerts.TryGetValue(bk, out var l)) slabVerts[bk] = l = new List<int>(256);
            for (int i = v0; i < bk.v.Count; i++) l.Add(i);
        }

        /// <summary>Run by the closing pass after its road faces, while
        /// <see cref="skirtOpen"/> holds the road sheets' open edges (and
        /// <see cref="skirtOpenOwn"/> their own vertices), <see cref="skirtSheets"/>
        /// the road buckets and <see cref="roadGrid"/> their lying triangles.</summary>
        static IEnumerable<int> RoadSlab(CityMap map, TileMeshes tm)
        {
            slabTongues = slabFaces = slabTris = slabSeated = 0; slabTongueM = slabFaceM = 0f; slabMs = 0;
            foreach (var l in slabVerts.Values) l.Clear();
            slabFor = tm;
            if (!RoadSlabOn) yield break;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var o = tm.origin;
            var probes = slabProbe;
            // the road sheets' open edges again, welded at 0.5 mm (the closing pass's 2 mm
            // weld took two sheets a millimetre apart for one: a sliver of a crack)
            OpenEdges(skirtSheets, false, null, null, true, PaveDepthOn);
            WeldLaps();   // (ROADS-3B) PSX_CITY_PAVEDEPTH: a 0.5-15 mm lap brought down onto the pavement past (CityMeshes.PaveDepth.cs)
            // the standing faces the closing pass laid (a piece it decided may have one, or not)
            slabFaceSegs.Clear(); slabFaceCells.Clear(); slabFaceBots.Clear();
            // (ROADS-3C, PSX_CITY_PAVEDEPTH) the road sheets' own standing triangles too (a profile's side face): cover only where they reach the land
            if (PaveDepthOn)
                foreach (var fb in skirtSheets)
                    for (int i = 0; i + 2 < fb.passT && i + 2 < fb.t.Count; i += 3)
                    {
                        Vector3 c0 = fb.v[fb.t[i]], c1 = fb.v[fb.t[i + 1]], c2 = fb.v[fb.t[i + 2]];
                        var n3 = Vector3.Cross(c1 - c0, c2 - c0);
                        if (Mathf.Abs(n3.y) > 0.3f * n3.magnitude) continue;
                        Vector3 p = c0, q = c1; float best = PlanD2(c0, c1);
                        if (PlanD2(c1, c2) > best) { p = c1; q = c2; best = PlanD2(c1, c2); }
                        if (PlanD2(c0, c2) > best) { p = c0; q = c2; }
                        slabSegBot = Mathf.Min(c0.y, Mathf.Min(c1.y, c2.y));
                        SlabFaceSeg(p, q, Mathf.Max(c0.y, Mathf.Max(c1.y, c2.y)), new Vector2(n3.x, n3.z).normalized);
                        slabSegBot = float.NegativeInfinity;
                    }
            foreach (var fb in new[] { buckets[(int)Slot.Ground], buckets[(int)Slot.Pavement], buckets[(int)Slot.MedianBed], buckets[(int)Slot.Concrete], kerbBucket })
                for (int i = fb == kerbBucket ? 0 : fb.passT - fb.passT % 3; i + 2 < fb.t.Count; i += 3)
                {
                    Vector3 c0 = fb.v[fb.t[i]], c1 = fb.v[fb.t[i + 1]], c2 = fb.v[fb.t[i + 2]];
                    var n3 = Vector3.Cross(c1 - c0, c2 - c0);
                    if (Mathf.Abs(n3.y) > 0.3f * n3.magnitude) continue;
                    // its plan extent: the two corners furthest apart in plan
                    Vector3 p = c0, q = c1; float best = PlanD2(c0, c1);
                    if (PlanD2(c1, c2) > best) { p = c1; q = c2; best = PlanD2(c1, c2); }
                    if (PlanD2(c0, c2) > best) { p = c0; q = c2; }
                    float yTop = Mathf.Max(c0.y, Mathf.Max(c1.y, c2.y));
                    slabSegBot = Mathf.Min(c0.y, Mathf.Min(c1.y, c2.y));   // (ROADS-3C) how far down it reaches
                    SlabFaceSeg(p, q, yTop, new Vector2(n3.x, n3.z).normalized);
                    slabSegBot = float.NegativeInfinity;
                }
            // the kerb faces' top edges in plan (a kerb drawn ALONG an edge, not one that only meets its corners)
            slabKerbPairs.Clear();
            for (int i = 0; i + 2 < kerbBucket.t.Count; i += 3)
            {
                Vector3 c0 = kerbBucket.v[kerbBucket.t[i]], c1 = kerbBucket.v[kerbBucket.t[i + 1]], c2 = kerbBucket.v[kerbBucket.t[i + 2]];
                slabKerbPairs.Add(PairXZ(c0, c1)); slabKerbPairs.Add(PairXZ(c1, c2)); slabKerbPairs.Add(PairXZ(c2, c0));
            }
            for (int ei = 0; ei < skirtOpen.Count && ei < skirtOpenOwn.Count; ei++)
            {
                // a step of the tile job every SlabEdgesAStep edges (city-build-hitches: an
                // Uptown lot tile's pass ran 450-600 ms in one go)
                if (ei > 0 && ei % SlabEdgesAStep == 0) { clock.Stop(); yield return 0; clock.Start(); }
                var (A0, B0, nrm, bi) = skirtOpen[ei];
                var (ga, gb) = skirtOpenOwn[ei];
                if (bi >= skirtSheets.Count) continue;
                var bk = skirtSheets[bi];
                int la = ga - openSheetOff[bi], lb = gb - openSheetOff[bi];
                if (la < 0 || lb < 0 || la >= bk.v.Count || lb >= bk.v.Count) continue;
                Vector3 A = bk.v[la], B = bk.v[lb];
                Vector2 uA = bk.uv[la], uB = bk.uv[lb];
                float len = Vector2.Distance(new Vector2(A.x, A.z), new Vector2(B.x, B.z));
                slabPd = PaveDepthOn && !(lotMapFor != null && LotPaved(lotMapFor, new Vector2((A.x + B.x) * 0.5f + o.x - nrm.x * 0.3f, (A.z + B.z) * 0.5f + o.z - nrm.y * 0.3f)));
                if (len < 0.02f) continue;
                // the closing pass's own pieces (2 m) along it: a face it laid stays its
                int pieces = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(new Vector2(A0.x, A0.z), new Vector2(B0.x, B0.z)) / SkirtStepM));
                bool taken = false;
                for (int pc = 0; pc < pieces && !taken; pc++)
                    taken = slabTaken.Contains(KeyXZ(Vector3.Lerp(A0, B0, (pc + 0.5f) / pieces)));   // as that pass cut it (welded corners)
                // (a piece that pass decided still takes a tongue: it lies under the pavement past, clear of any face)

                // what lies beside it, at five points along it
                bool level = false, levelFar = true, lower = false;
                float lowest = float.PositiveInfinity, top = Mathf.Max(A.y, B.y);
                bool under = false;
                float maxStep = 0f;   // (ROADS-3) the tallest step at one probe (a sloping edge: not its top less the lowest land)
                for (int k = 0; k < probes.Length; k++)
                {
                    var q = Vector3.Lerp(A, B, probes[k]);
                    float n1x = q.x + nrm.x * 0.05f, n1z = q.z + nrm.y * 0.05f;
                    // (the bands overlap by a millimetre: pavement 2-3 mm under gets both)
                    bool lv = roadGrid.Between(n1x, n1z, q.y - RiserMinM - 0.001f, q.y + SeamHiM, true) > float.NegativeInfinity;
                    if (lv)
                    {
                        level = true;
                        if (levelFar && roadGrid.Between(q.x + nrm.x * 0.3f, q.z + nrm.y * 0.3f, q.y - RiserMinM - 0.001f, q.y + SeamHiM, true) == float.NegativeInfinity) levelFar = false;
                    }
                    // the land beside: the lattice, the ground's sheets, lower pavement
                    float land = LatticeY(map, n1x + o.x, n1z + o.z);
                    land = Mathf.Max(land, groundGrid.Between(n1x, n1z, land, q.y + 0.3f));
                    land = Mathf.Max(land, roadGrid.Between(n1x, n1z, land, q.y + 0.3f));
                    if (land < q.y - RiserMinM) { lower = true; lowest = Mathf.Min(lowest, land); maxStep = Mathf.Max(maxStep, q.y - land); }
                }
                // (ROADS-3, PSX_CITY_PAVEDEPTH) a step of a few cm (a lot's 40 mm course) always takes its
                // face: one that short cannot stand in another road's lanes, and without it the eye saw
                // under the lifted sheet wherever pavement lay a hand under its edge
                float stepH = slabPd ? maxStep : top - lowest;
                if (lower && stepH <= SlabMax && !(slabPd && stepH <= PaveStepFaceM))
                    for (int k = 0; k < probes.Length && !under; k++)
                    {
                        // a lower road reaching in under the sheet, more than a hand down: a face
                        // would stand in its lanes (a ribbon poking a few cm under a fan's mouth
                        // is the step itself: its face is what closes it)
                        var q = Vector3.Lerp(A, B, probes[k]);
                        if (roadGrid.Between(q.x - nrm.x * 0.1f, q.z - nrm.y * 0.1f, q.y - SlabMax - 0.1f, q.y - 0.05f, true) > float.NegativeInfinity) under = true;
                    }
                if (slabProbeAt.x > -1e8f && Vector2.Distance(new Vector2((A.x + B.x) * 0.5f + o.x, (A.z + B.z) * 0.5f + o.z), slabProbeAt) < 6f)
                    slabProbeLog?.Add($"SLAB PROBE edge ({A.x + o.x:0.00},{A.y + o.y:0.000},{A.z + o.z:0.00})-({B.x + o.x:0.00},{B.y + o.y:0.000},{B.z + o.z:0.00}) nrm ({nrm.x:0.00},{nrm.y:0.00}) bucket {bi} taken {taken} level {level} far {levelFar} lower {lower} lowest {lowest + o.y:0.000} under {under} kerb {SlabKerbAlong(A, B, A0, B0)}");
                // A JOIN (pavement past level with it or higher) takes a face too, JoinFaceM deep:
                // a ray through a crack between two sheets meets the face of the sheet across it
                // (each sheet's face looks across the crack at the other, so whichever side the
                // eye is on, the face it meets is turned to it). The first version laid a tongue
                // out under the pavement past, falling 1 in 12: it started level with that
                // pavement and the flicker finder counted the depth ties (456 -> 899 px).
                bool faceLow = lower && !under && stepH <= SlabMax;
                // (a face already standing along it, turned the same way - the closing pass's, or
                // the slab's own on another sheet whose edge runs on this line: two sheets overlapping
                // at a fan's chord - is cover; the face across a crack, turned the other way, is not)
                // (ROADS-3C, PSX_CITY_PAVEDEPTH) a face covers only if it reaches the land: a ribbon's 15 cm kerb
                // face over a 0.5 m bank was taken as cover and the bank under it stood open (see-under)
                int cover = faceLow || level ? SlabFaceCover(A, B, nrm, slabPd && faceLow ? lowest + 0.03f : float.PositiveInfinity) : 0;
                if (slabProbeAt.x > -1e8f && Vector2.Distance(new Vector2((A.x + B.x) * 0.5f + o.x, (A.z + B.z) * 0.5f + o.z), slabProbeAt) < 6f)
                    slabProbeLog?.Add($"   -> stepH {stepH:0.000} faceLow {faceLow} cover {cover}");
                taken = cover > 0;
                if ((faceLow || level) && cover < slabProbe.Length)
                {
                    float bot = faceLow ? lowest - SlabTuckM : float.PositiveInfinity;
                    if (level) bot = Mathf.Min(bot, Mathf.Min(A.y, B.y) - JoinFaceM);
                    // a kerb face drawn along it already (a fan's chord): from its foot
                    bool kerb = SlabKerbAlong(A, B, A0, B0);
                    float yA = kerb ? A.y - KerbFaceM : A.y, yB = kerb ? B.y - KerbFaceM : B.y;
                    // where the closing pass laid part of a face along it, the slab's stands 5 mm in
                    // under the sheet's edge: never in the same plane as that one's
                    // Every face stands 4 mm in under its sheet's edge and starts a millimetre
                    // under it: a face whose top WAS the edge met the sheet across the join in one
                    // line of pixels (the flicker finder, S Tryon at Winona: junction | tw3t 0 -> 97 px)
                    // A STEP's face (the land or pavement past lower: a fan's mouth over a ribbon's end)
                    // keeps its top on the edge: inset and dropped, it left a millimetre's window over
                    // it that every ray flatter than 14 degrees - the driver's - looked through to the
                    // lattice (the owner's line came back, round 5). The sheet past is lower there:
                    // nothing to tie with.
                    // (a step of under 6 mm is a join's sliver: inset like one - its top on the edge
                    // met the sheet a few mm under it in a line of pixels, S Tryon at Winona)
                    bool smallStep = faceLow && Mathf.Min(A.y, B.y) - lowest < 0.006f;
                    var inset = !faceLow || smallStep ? new Vector3(-nrm.x, 0f, -nrm.y) * (taken ? 0.006f : 0.004f) + Vector3.down * 0.001f
                              : taken ? new Vector3(-nrm.x, 0f, -nrm.y) * 0.005f : Vector3.zero;
                    // SEATED STEP (cityinteg 2026-11-11): where the sheet past is a ROAD sheet whose
                    // edge runs on this line (a fan's mouth 12 mm over a ribbon's end row), the face
                    // stops ON that sheet's edge, its foot at the ribbon's own height at each end,
                    // instead of 3 cm through it. Through it, the face met the ribbon's last row in
                    // one line of pixels the width of the road (the flicker finder, S Tryon at
                    // Winona: junction | tw3t 97 px); seated, the two share the line and the riser
                    // is closed from the ribbon to the fan's edge (no slot, no see-through).
                    // PSX_CITY_SLABSEAT=0: through, as the seams round left it.
                    if (faceLow && !level && !kerb && cover == 0 && SlabSeatOn && top - lowest < SeatMaxStepM)
                    {
                        float sA = SlabSeatY(A, nrm), sB = SlabSeatY(B, nrm);
                        if (!float.IsNaN(sA) && !float.IsNaN(sB) && A.y - sA > 0.0005f && B.y - sB > 0.0005f)
                        {
                            SlabLaySeated(A, B, sA, sB, uA, uB, nrm, bk);
                            SlabFaceSeg(A, B, Mathf.Max(A.y, B.y), nrm);
                            slabSeated++;
                            continue;
                        }
                    }
                    // (ROADS-3, PSX_CITY_PAVEDEPTH) a step face on a SLOPING edge: one flat foot (the lowest
                    // land along it) stood over the low end, so the face was dropped whole and the eye saw
                    // under the sheet (a lot on a hill, a ribbon on a grade). Each end its own foot: the land
                    // beside that end, tucked SlabTuckM under it.
                    if (slabPd && faceLow && !level)
                    {
                        var pA = (kerb ? new Vector3(A.x, yA, A.z) : A) + inset; var pB = (kerb ? new Vector3(B.x, yB, B.z) : B) + inset;
                        float fA = Mathf.Min(SlabLandBeside(map, o, A, nrm) - SlabTuckM, pA.y - 0.006f);
                        float fB = Mathf.Min(SlabLandBeside(map, o, B, nrm) - SlabTuckM, pB.y - 0.006f);
                        if (pA.y - fA <= SlabMax + SlabTuckM && pB.y - fB <= SlabMax + SlabTuckM)
                        {
                            SlabLaySeated(pA, pB, fA, fB, uA, uB, nrm, bk);
                            SlabFaceSeg(pA, pB, Mathf.Max(pA.y, pB.y), nrm);
                            continue;
                        }
                    }
                    if (Mathf.Min(yA, yB) > bot + 0.005f)
                    {
                        var pA = (kerb ? new Vector3(A.x, yA, A.z) : A) + inset; var pB = (kerb ? new Vector3(B.x, yB, B.z) : B) + inset;
                        SlabAdd(new SlabPiece { A = pA, B = pB, uA = uA, uB = uB, nrm = nrm, bk = bk, kind = kerb ? 2 : taken ? 3 : 1, bot = bot });
                        SlabFaceSeg(pA, pB, Mathf.Max(pA.y, pB.y), nrm);
                    }
                }
            }
            clock.Stop(); yield return 0; clock.Start();
            SlabEmit();
            slabMs = clock.Elapsed.TotalMilliseconds;
        }

        /// <summary>PSX_CITY_SLABSEAT=0: step faces go 3 cm through a ribbon under them (the seams round's own).</summary>
        public static bool SlabSeatOn = System.Environment.GetEnvironmentVariable("PSX_CITY_SLABSEAT") != "0";
        /// <summary>Seat only risers up to this (a fan's 12 mm; never a verge or a kerb).</summary>
        const float SeatMaxStepM = 0.05f;
        public static int slabSeated;

        /// <summary>The height of the road sheet lying just past an edge end
        /// (3 mm out), lower than the end by 0.5 mm to 6 cm; NaN where there is none.</summary>
        static float SlabSeatY(Vector3 P, Vector2 nrm)
        {
            float y = roadGrid.Between(P.x + nrm.x * 0.003f, P.z + nrm.y * 0.003f, P.y - 0.06f, P.y - 0.0005f);   // (the height: any=true returns hi)
            return y > float.NegativeInfinity ? y : float.NaN;
        }

        /// <summary>(ROADS-3) The land (lattice, ground sheets, lower pavement) 5 cm past an edge end, under it.</summary>
        static float SlabLandBeside(CityMap map, Vector3 o, Vector3 P, Vector2 nrm)
        {
            float x = P.x + nrm.x * 0.05f, z = P.z + nrm.y * 0.05f;
            float land = LatticeY(map, x + o.x, z + o.z);
            land = Mathf.Max(land, groundGrid.Between(x, z, land, P.y + 0.3f));
            land = Mathf.Max(land, roadGrid.Between(x, z, land, P.y + 0.3f));
            return Mathf.Min(land, P.y);
        }

        /// <summary>A step face from the sheet's edge down to the sheet past's own edge heights (not merged into runs).</summary>
        static void SlabLaySeated(Vector3 A, Vector3 B, float sA, float sB, Vector2 uA, Vector2 uB, Vector2 nrm, Bucket bk)
        {
            if ((B.x - A.x) * nrm.y - (B.z - A.z) * nrm.x < 0f)
            { var t = A; A = B; B = t; var u = uA; uA = uB; uB = u; float s = sA; sA = sB; sB = s; }
            int v0 = bk.v.Count;
            bk.Face(new Vector3(A.x, sA, A.z), A, B, new Vector3(B.x, sB, B.z), new Vector3(nrm.x, 0f, nrm.y), uA, uA, uB, uB);
            slabFaces++; slabFaceM += Vector2.Distance(new Vector2(A.x, A.z), new Vector2(B.x, B.z));
            SlabMark(bk, v0);
            slabTris += 2;
        }

        struct SlabPiece { public Vector3 A, B; public Vector2 uA, uB, nrm; public Bucket bk; public int kind; public float run, bot; public bool used; }
        static readonly List<SlabPiece> slabPieces = new List<SlabPiece>(4096);
        static readonly Dictionary<(Bucket, int, long), int> slabStartAt = new Dictionary<(Bucket, int, long), int>();

        /// <summary>A piece, oriented so its outward side is on its right in
        /// plan (A to B), so the next piece along the same edge starts where it ends.</summary>
        static void SlabAdd(SlabPiece p)
        {
            if ((p.B.x - p.A.x) * p.nrm.y - (p.B.z - p.A.z) * p.nrm.x < 0f)
            { var t = p.A; p.A = p.B; p.B = t; var u = p.uA; p.uA = p.uB; p.uB = u; }
            slabPieces.Add(p);
        }

        /// <summary>The pieces laid, runs of them along one straight edge of
        /// one sheet merged into one quad (the ribbons' sections every metre or
        /// two made a quad each: twice the triangles for nothing). A run goes
        /// on only while the next piece starts on this one's end (0.1 mm),
        /// turns under half a degree, and its corner lies within a millimetre
        /// of the run's chord and not under it (in a sag the chord would stand
        /// over the pavement); at most 24 m.</summary>
        static void SlabEmit()
        {
            slabStartAt.Clear();
            for (int i = 0; i < slabPieces.Count; i++)
            {
                var p = slabPieces[i];
                slabStartAt[(p.bk, p.kind, KeyFine(p.A))] = i;
            }
            slabEndAt.Clear();
            foreach (var p in slabPieces) slabEndAt.Add((p.bk, p.kind, KeyFine(p.B)));
            // runs start at a piece nothing ends on first, then whatever is left (a closed ring)
            for (int pass = 0; pass < 2; pass++)
            for (int i = 0; i < slabPieces.Count; i++)
            {
                var p = slabPieces[i];
                if (p.used) continue;
                if (pass == 0 && slabEndAt.Contains((p.bk, p.kind, KeyFine(p.A)))) continue;
                p.used = true;
                var run = p;
                float bot = p.bot;
                var dir = new Vector2(p.B.x - p.A.x, p.B.z - p.A.z).normalized;
                int cur = i; int guard = 0;
                var corners = slabCorners; corners.Clear();
                while (guard++ < 64 && slabStartAt.TryGetValue((p.bk, p.kind, KeyFine(run.B)), out int nx) && nx != i)
                {
                    var q = slabPieces[nx];
                    if (q.used || Mathf.Abs(q.run - p.run) > 1e-4f) break;
                    var qd = new Vector2(q.B.x - q.A.x, q.B.z - q.A.z);
                    if (qd.sqrMagnitude < 1e-8f || Vector2.Dot(qd.normalized, dir) < 0.99996f) break;
                    if (Vector2.Distance(new Vector2(p.A.x, p.A.z), new Vector2(q.B.x, q.B.z)) > 24f) break;
                    // every corner so far within a millimetre of the new chord, never under it
                    corners.Add(run.B);
                    bool fits = true;
                    foreach (var c in corners)
                    {
                        float t = ChordT(p.A, q.B, c);
                        var on = Vector3.Lerp(p.A, q.B, t);
                        if (new Vector2(on.x - c.x, on.z - c.z).sqrMagnitude > 1e-6f || on.y > c.y + 0.0002f || on.y < c.y - 0.0003f) { fits = false; break; }
                    }
                    if (!fits) { corners.RemoveAt(corners.Count - 1); break; }
                    q.used = true; slabPieces[nx] = q;
                    run.B = q.B; run.uB = q.uB; bot = Mathf.Min(bot, q.bot);
                    cur = nx;
                }
                slabPieces[i] = p;
                run.bot = bot;
                Lay(run);
            }
            slabPieces.Clear();
        }
        static readonly List<Vector3> slabCorners = new List<Vector3>(64);
        static readonly HashSet<(Bucket, int, long)> slabEndAt = new HashSet<(Bucket, int, long)>();
        static long KeyFine(Vector3 v) => ((long)Mathf.RoundToInt(v.x * 10000f) << 32) ^ (uint)Mathf.RoundToInt(v.z * 10000f) ^ ((long)Mathf.RoundToInt(v.y * 1000f) << 20);
        static float ChordT(Vector3 a, Vector3 b, Vector3 c)
        {
            var d = new Vector2(b.x - a.x, b.z - a.z);
            float L2 = d.sqrMagnitude;
            return L2 < 1e-10f ? 0f : Mathf.Clamp01(Vector2.Dot(new Vector2(c.x - a.x, c.z - a.z), d) / L2);
        }

        static void Lay(SlabPiece p)
        {
            var bk = p.bk;
            int v0 = bk.v.Count;
            float len = Vector2.Distance(new Vector2(p.A.x, p.A.z), new Vector2(p.B.x, p.B.z));
            if (p.kind == 0)
            {
                var off = new Vector3(p.nrm.x * p.run, -p.run * TongueFall, p.nrm.y * p.run);
                // facing up and out (the side a ray through the join comes from above)
                bk.Face(p.A, p.A + off, p.B + off, p.B, new Vector3(p.nrm.x * TongueFall, 1f, p.nrm.y * TongueFall), p.uA, p.uA, p.uB, p.uB);
                slabTongues++; slabTongueM += len;
            }
            else
            {
                var Ab = new Vector3(p.A.x, p.bot, p.A.z); var Bb = new Vector3(p.B.x, p.bot, p.B.z);
                bk.Face(Ab, p.A, p.B, Bb, new Vector3(p.nrm.x, 0f, p.nrm.y), p.uA, p.uA, p.uB, p.uB);
                slabFaces++; slabFaceM += len;
            }
            SlabMark(bk, v0);
            slabTris += 2;
        }
        const int SlabEdgesAStep = 256;
        static readonly float[] slabProbe = { 0.15f, 0.5f, 0.85f };
        static readonly HashSet<(long, long)> slabKerbPairs = new HashSet<(long, long)>();
        static float slabSegBot = float.NegativeInfinity;
        static readonly List<float> slabFaceBots = new List<float>(1024);
        static readonly List<(Vector2 a, Vector2 b, float yTop, Vector2 facing)> slabFaceSegs = new List<(Vector2, Vector2, float, Vector2)>(1024);
        /// <summary>A standing face for the cover test: plan extent, top, which way it faces.</summary>
        static void SlabFaceSeg(Vector3 p, Vector3 q, float yTop, Vector2 facing)
        {
            int si = slabFaceSegs.Count;
            slabFaceSegs.Add((new Vector2(p.x, p.z), new Vector2(q.x, q.z), yTop, facing));
            slabFaceBots.Add(slabSegBot);
            int x0 = Mathf.FloorToInt(Mathf.Min(p.x, q.x) / 2f), x1 = Mathf.FloorToInt(Mathf.Max(p.x, q.x) / 2f);
            int z0 = Mathf.FloorToInt(Mathf.Min(p.z, q.z) / 2f), z1 = Mathf.FloorToInt(Mathf.Max(p.z, q.z) / 2f);
            for (int cz = z0; cz <= z1; cz++) for (int cx = x0; cx <= x1; cx++)
                {
                    long ck = ((long)cx << 32) ^ (uint)cz;
                    if (!slabFaceCells.TryGetValue(ck, out var cl)) slabFaceCells[ck] = cl = new List<int>(4);
                    cl.Add(si);
                }
        }
        static readonly Dictionary<long, List<int>> slabFaceCells = new Dictionary<long, List<int>>();
        static float PlanD2(Vector3 a, Vector3 b) { float dx = a.x - b.x, dz = a.z - b.z; return dx * dx + dz * dz; }
        /// <summary>Does a standing face the closing pass laid run along A..B
        /// (within a centimetre in plan, its top within a centimetre of the
        /// edge) at its three probe points? Then the slab lays none there (two
        /// faces in one plane would fight for the pixels).</summary>
        static int SlabFaceCover(Vector3 A, Vector3 B, Vector2 facing, float needBot = float.PositiveInfinity)
        {
            int n = 0;
            foreach (float f in slabProbe)
            {
                var q = Vector3.Lerp(A, B, f);
                var q2 = new Vector2(q.x, q.z);
                bool hit = false;
                if (slabFaceCells.TryGetValue(((long)Mathf.FloorToInt(q.x / 2f) << 32) ^ (uint)Mathf.FloorToInt(q.z / 2f), out var cl))
                    foreach (int si in cl)
                    {
                        var (a, b, yTop, fc) = slabFaceSegs[si];
                        if (yTop < q.y - 0.01f || Vector2.Dot(fc, facing) < 0.7f) continue;
                        if (slabFaceBots[si] > needBot) continue;   // (ROADS-3C) stops short of the land: no cover
                        var d = b - a; float L2 = d.sqrMagnitude;
                        float t = L2 > 1e-8f ? Mathf.Clamp01(Vector2.Dot(q2 - a, d) / L2) : 0f;
                        if ((a + d * t - q2).sqrMagnitude < 1e-4f) { hit = true; break; }
                    }
                if (hit) n++;
            }
            return n;
        }
        static bool SlabKerbAlong(Vector3 A, Vector3 B, Vector3 A0, Vector3 B0) =>
            slabKerbPairs.Contains(PairXZ(A, B)) || slabKerbPairs.Contains(PairXZ(A0, B0));
        /// <summary>Probe only: PSX_SLAB_PROBE=x,z logs every open edge within 6 m of it.</summary>
        public static List<string> slabProbeLog;
        public static Vector2 slabProbeAt = ParseProbe();
        static Vector2 ParseProbe()
        {
            var s = System.Environment.GetEnvironmentVariable("PSX_SLAB_PROBE");
            if (string.IsNullOrEmpty(s)) return new Vector2(-1e9f, -1e9f);
            var f = s.Split(',');
            return new Vector2(float.Parse(f[0], System.Globalization.CultureInfo.InvariantCulture), float.Parse(f[1], System.Globalization.CultureInfo.InvariantCulture));
        }

        /// <summary>After the roads mesh's normals: the slab's vertices take
        /// the road's up normal, so a face or tongue shades as the pavement
        /// beside it (a 12 mm face lit as a wall was a line of its own).</summary>
        static void SlabNormals(TileMeshes tm, Slot[] roadSlots)
        {
            if (slabFor != tm || tm.roads == null || roadSlots == null) return;
            // (ROADS-3, PSX_CITY_PAVEDEPTH) a face keeps its own normal, turned out: lit from the
            // side as the edge of a solid, darker than the top, never more road top (PaveDepth.cs)
            // (ROADS-3C) the side normal is withdrawn: at 1080 lines it drew a dark line along ribbons and fans that OLD did not have
            bool any = false;
            foreach (var l in slabVerts.Values) if (l.Count > 0) { any = true; break; }
            if (!any) return;
            var nrm = new List<Vector3>(tm.roads.vertexCount);
            tm.roads.GetNormals(nrm);
            if (nrm.Count != tm.roads.vertexCount) return;
            int baseV = 0;
            foreach (var s in roadSlots)
            {
                var bk = buckets[(int)s];
                if (slabVerts.TryGetValue(bk, out var l))
                    foreach (int i in l)
                        if (baseV + i < nrm.Count) nrm[baseV + i] = Vector3.up;
                baseV += bk.Count;
            }
            tm.roads.SetNormals(nrm);
        }
    }
}
