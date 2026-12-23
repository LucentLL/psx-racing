using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// What a stretch of Charlotte road is PAINTED like, as a closed table.
    ///
    /// The exporter hands every edge a real lane count, whether it is one
    /// carriageway of a divided road, and which kind of road it is; the
    /// texture that carries the markings is drawn per PROFILE (lanes x
    /// direction x shoulder class), so the mesh, the painter and the
    /// material table all read the same row here. The road's paved width is
    /// DERIVED from the row — the lane ladder is 3.6576 m and never
    /// stretches — which is what keeps a painted lane the width of a real
    /// one whatever OSM's tag said.
    ///
    /// Shoulders are asymmetric on a one-way carriageway and given IN THE
    /// DIRECTION OF TRAVEL: a freeway's outside (right) shoulder is a full
    /// 3 m, its inside one 1.2 m. That asymmetry is most of what makes a
    /// carriageway read as one side of a freeway rather than as a wide
    /// one-way street.
    /// </summary>
    public static class RoadProfiles
    {
        public const float LaneM = 3.6576f;

        public enum Kind : byte { Street = 0, OneWayStreet, Ramp, Expressway, Motorway }

        public struct Profile
        {
            public Kind kind;
            public bool oneway;
            public int lanes;          // total, both directions on a two-way road
            public bool turnLane;      // two-way with a centre turn lane (TWLTL)
            public float shl, shr;     // paved shoulder left / right of travel
            public string key;         // texture / material name stem

            public float Width => lanes * LaneM + shl + shr;
            /// <summary>Metres from the left edge to the centre of the
            /// carriageway paint (the double yellow, or the turn lane).</summary>
            public float LanesPerSide => oneway ? lanes : (lanes - (turnLane ? 1 : 0)) * 0.5f;
        }

        static Profile TW(int lanes, bool turn) => new Profile
        { kind = Kind.Street, oneway = false, lanes = lanes, turnLane = turn, shl = 0.3f, shr = 0.3f, key = "tw" + lanes + (turn ? "t" : "") };
        static Profile OW(int lanes) => new Profile
        { kind = Kind.OneWayStreet, oneway = true, lanes = lanes, shl = 0.3f, shr = 0.3f, key = "ow" + lanes };
        static Profile Ramp(int lanes) => new Profile
        { kind = Kind.Ramp, oneway = true, lanes = lanes, shl = 0.6f, shr = 1.8f, key = "ramp" + lanes };
        static Profile Xw(int lanes) => new Profile
        { kind = Kind.Expressway, oneway = true, lanes = lanes, shl = 0.9f, shr = 2.4f, key = "xw" + lanes };
        static Profile Mw(int lanes) => new Profile
        { kind = Kind.Motorway, oneway = true, lanes = lanes, shl = 1.2f, shr = 3.0f, key = "mw" + lanes };

        /// <summary>Every profile the painter draws, in slot order.</summary>
        public static readonly Profile[] All =
        {
            TW(2, false), TW(3, true), TW(4, false), TW(5, true), TW(6, false),
            OW(1), OW(2), OW(3), OW(4),
            Ramp(1), Ramp(2), Ramp(3),
            Xw(2), Xw(3), Xw(4),
            Mw(2), Mw(3), Mw(4), Mw(5), Mw(6),
            // THE ROAD-LINES ROUND (2026-11-16): the seven-lane street - three lanes each way and a centre
            // two-way left-turn lane (North Tryon Street east of Sugar Creek Road: OSM lanes=7, lanes:both_ways=1).
            // "A seven-lane surface street is painted as six, which nobody driving it will count" - the owner
            // did: the lane sets the six lanes could not hold relayed the double yellow a lane sideways.
            // APPENDED: the first BaseCount rows' order is baked into every city scene's material slots
            // (CityMeshes.SlotOf); a row after them takes its slots at the END of the slot table.
            TW(7, true),
            // LANES-9 (2026-12-23): FIVE LANES ONE WAY, a street's carriageway at the lights (two left-turn lanes, two or three through,
            // one right: North Tryon Street, W T Harris Boulevard, University City Boulevard, East 4th Street) and an expressway's (East
            // Independence: four lanes and the express lane). Only the lane plan (PSX_CITY_SURVEYLANES) gives an edge these rows; IndexFor
            // never does, so the map's own roads are what they were. Their material slots follow every other slot (Slot.RoadYFirst).
            OW(5), Xw(5),
        };
        /// <summary>The rows whose material slots are the scene-baked first block (CityMeshes.Slot.RoadFirst...).</summary>
        public const int BaseCount = 20;
        /// <summary>The seven-lane two-way street (3 + TWLTL + 3).</summary>
        public const int Tw7 = 20;
        /// <summary>Five lanes one way: a street's carriageway, an expressway's (the lane plan only).</summary>
        public const int Ow5 = 21, Xw5 = 22;
        /// <summary>The rows whose slots are the block CityMeshes.Slot.RoadXFirst (up to here) and RoadYFirst (from here).</summary>
        public const int SecondCount = 21;
        /// <summary>The table's length as a CONSTANT, because CityMeshes.Slot
        /// counts material slots from it and an enum member has to be one.
        /// The static initialiser below shouts if the table drifts.</summary>
        public const int ProfileCount = 23;
        public static int Count => All.Length;
        /// <summary>The row of that kind with so many lanes in all, or -1 (LANES-11).</summary>
        public static int RowOf(Kind kind, int lanes) { for (int i = 0; i < All.Length; i++) if (All[i].kind == kind && All[i].lanes == lanes) return i; return -1; }

        static RoadProfiles()
        {
            if (All.Length != ProfileCount)
                Debug.LogError("RoadProfiles.All has " + All.Length + " rows but ProfileCount says " + ProfileCount);
        }

        /// <summary>Half a painted line's width (a 12 cm line) - the least;
        /// <see cref="PaintHalfOf"/> is what a profile paints.</summary>
        public const float PaintHalfM = 0.06f;

        /// <summary>The road texture's width in texels: 256, the PS1 page,
        /// for every profile (owner Q3, roads pass L2: no 512 exception - the
        /// importer capped the five wide ones to 256 anyway, which left their
        /// 12 cm lines 1.2 texels wide and flickering).</summary>
        public static int TexWidthOf(Profile pr) => 256;

        /// <summary>Half a painted line's width on profile <paramref name="pr"/>:
        /// 6 cm, or just over one texel where a texel is wider (a 22 m road at
        /// 256 px), so every line covers at least TWO texels (Q3) - a line one
        /// texel wide does not thin with distance, it flickers.</summary>
        public static float PaintHalfOf(Profile pr) => Mathf.Max(PaintHalfM, 1.01f * pr.Width / TexWidthOf(pr));

        /// <summary>Half a YELLOW centre line's width: a double yellow (and a
        /// TWLTL boundary pair) is two lines 24 cm apart, and a pair needs a
        /// texel of pavement between its lines or it reads as ONE line. Where
        /// two lines of two texels and a gap do not fit in 24 cm (a texel over
        /// 8 cm: tw6, 22.5 m at 256 px) the pair keeps its 12 cm lines - the
        /// smoothness gate's plan (linegate.mjs) holds the pair 24 cm apart -
        /// and is the one exception to two texels a line (PAINT V9 lists it).</summary>
        public static float YellowHalfOf(Profile pr)
        {
            float texel = pr.Width / TexWidthOf(pr);
            return !pr.oneway && 4f * PaintHalfM < 3f * texel ? PaintHalfM : PaintHalfOf(pr);
        }

        /// <summary>The profile's own split: lanes each way and the centre
        /// (0 none, 1 double yellow, 2 TWLTL) its texture is painted with.</summary>
        public static void DefaultSplit(Profile pr, out int nF, out int nB, out int centre)
        {
            if (pr.oneway) { nF = pr.lanes; nB = 0; centre = 0; return; }
            int t = pr.turnLane ? 1 : 0;
            nF = nB = (pr.lanes - t) / 2;
            centre = pr.turnLane ? 2 : 1;
        }

        /// <summary>
        /// Every line the painter draws on a profile, as m (metres from the
        /// texture's LEFT edge, the left of travel) and kind (LineModel.KEdgeP
        /// the left edge line - yellow on any one-way roadway - KEdgeM the
        /// right one, KYellow, KYellowDash, KWhiteDash). The ONE layout: the
        /// painter (PSXRacingBuilder.DrawProfileTex) and the line model
        /// (CityMeshes' paint columns) both read it.
        /// </summary>
        public static void PaintLines(Profile pr, System.Collections.Generic.List<float> m, System.Collections.Generic.List<byte> kind)
        {
            DefaultSplit(pr, out int nF, out int nB, out int centre);
            LinesFor(pr, nF, nB, centre, true, m, kind);
        }

        /// <summary>
        /// THE PAINT RULE (MUTCD part 3; roads pass L2): the lines a profile's
        /// width carries for one line set, m from the LEFT (plus) edge. Across
        /// from the plus edge: the white edge line (yellow on a one-way roadway,
        /// its left edge), the nB lanes that travel b->a with broken white
        /// between them, the centre - the DOUBLE YELLOW between the two
        /// directions wherever they meet (an uneven 2+1 split included), or a
        /// TWLTL (solid yellow outside, broken yellow inside, each boundary),
        /// or nothing (a two-way road one lane wide) - then the nF lanes the
        /// other way and the right edge line. An UNMARKED road (owner Q1: a
        /// residential, unclassified, living or service street) has no lines
        /// at all. nF + nB (+1 for a TWLTL) is the profile's lane count; the
        /// caller has checked it.
        /// </summary>
        public static void LinesFor(Profile pr, int nF, int nB, int centre, bool marked,
                                    System.Collections.Generic.List<float> m, System.Collections.Generic.List<byte> kind)
        {
            m.Clear(); kind.Clear();
            if (!marked) return;
            // positions on the 12 cm grid they have always had (the edge line
            // 6 cm in from the shoulder, a pair 24 cm apart: the smoothness
            // gate's plan, tools/city/lib/linegate.mjs, mirrors them); only a
            // line's WIDTH grows with the texel (PaintHalfOf)
            float total = pr.Width, h = PaintHalfM;
            void Add(float at, byte k) { m.Add(at); kind.Add(k); }
            Add(pr.shl + h, LineModel.KEdgeP);
            Add(total - pr.shr - h, LineModel.KEdgeM);
            if (pr.oneway)
            {
                for (int i = 1; i < pr.lanes; i++) Add(pr.shl + LaneM * i, LineModel.KWhiteDash);
                return;
            }
            float medStart = pr.shl + nB * LaneM;
            for (int i = 1; i < nB; i++) Add(pr.shl + LaneM * i, LineModel.KWhiteDash);
            float farStart = medStart;
            if (centre == 2)
            {
                // two lines with a normal gap at each boundary of the turn lane
                Add(medStart - h * 2f, LineModel.KYellow);
                Add(medStart + h * 2f, LineModel.KYellowDash);
                Add(medStart + LaneM - h * 2f, LineModel.KYellowDash);
                Add(medStart + LaneM + h * 2f, LineModel.KYellow);
                farStart = medStart + LaneM;
            }
            else if (centre == 3)
            {
                // (LANES-5) a painted median: one solid yellow line each side of it (the outer one of a turn lane's pair, so
                // it runs on where the median turns into a bay), its diagonals laid by CityMeshes.PaintedMedians
                Add(medStart - h * 2f, LineModel.KYellow);
                Add(medStart + LaneM + h * 2f, LineModel.KYellow);
                farStart = medStart + LaneM;
            }
            else if (centre == 1)
            {
                // the double yellow: two normal lines, one normal gap
                Add(medStart - h * 2f, LineModel.KYellow);
                Add(medStart + h * 2f, LineModel.KYellow);
            }
            for (int i = 1; i < nF; i++) Add(farStart + LaneM * i, LineModel.KWhiteDash);
        }

        /// <summary>The row an edge is drawn from. Lane counts clamp into the
        /// table rather than growing it: a seven-lane surface street is
        /// painted as six, which nobody driving it will count.</summary>
        public static int IndexFor(int cls, bool link, bool oneway, int lanes, bool turnLane)
        {
            if (!oneway)
            {
                // Two-way: 2, 3T, 4, 5T, 6. An odd count IS a turn lane; an
                // even count with a turn-lane tag rounds up to the next odd.
                int n = Mathf.Clamp(lanes, 2, 6);
                if (turnLane && n % 2 == 0 && n < 6) n++;
                if (n == 3 || n == 5) return n == 3 ? 1 : 3;
                return n <= 2 ? 0 : n == 4 ? 2 : 4;
            }
            if (link)
            {
                // Ramps and collector-distributor roads.
                if (cls >= 4) return 9 + Mathf.Clamp(lanes, 1, 3) - 1;
                return 5 + Mathf.Clamp(lanes, 1, 4) - 1;   // a surface-street slip: a one-way street
            }
            // A ONE-lane freeway carriageway - an express lane, a lane-drop
            // stub - is drawn with a ramp's section, not as a two-lane
            // motorway 11.5 m wide (WP-10: the I-485 express lanes are one
            // lane each way, side by side in the median).
            if (cls >= 4 && lanes <= 1) return 9;
            if (cls >= 5) return 15 + Mathf.Clamp(lanes, 2, 6) - 2;
            if (cls == 4) return 12 + Mathf.Clamp(lanes, 2, 4) - 2;
            return 5 + Mathf.Clamp(lanes, 1, 4) - 1;
        }
    }
}
