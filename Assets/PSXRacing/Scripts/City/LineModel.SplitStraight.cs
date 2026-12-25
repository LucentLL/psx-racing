using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// THE HALVES LEAVE A WIDE ROAD ON A STRAIGHT EDGE (LANES 143, 12-25). Where a two-way road opens into its two one-way halves, each half begins shifted sideways, so that its outer edge meets the
    /// road's (5.5 m at a five-lane road), and the shift faded over the speed's taper length (45 mph: 250 m) - while the half's own map line had long moved out to its place beside the median. The same
    /// distance counted twice: both halves ran 4 to 6 m too far out, over the verge and the sidewalk (Old Statesville n5045, Sunset n10329; 105 halves at 90 splits by PHOTOLANES' count, 12-25), and the
    /// road swelled where the overhead photo has straight edges. Here the shift is what is still MISSING between the half's own line and its place beside the wide road, never more than before: the
    /// outer edge runs straight on until the half's line has come out to it. Two halves without room beside each other (the road narrower than both) stay apart as far as they need, each by its part. A short island: at
    /// a half with a split at both ends the larger of the two counts, not the sum. The whole cross-section moves, no lane gets narrower. PSX_CITY_SPLITSTRAIGHT.
    /// </summary>
    public static partial class LineModel
    {
        public static bool SplitStraightOn = Part143("PSX_CITY_SPLITSTRAIGHT", false);
        /// <summary>The audit's list (node, half, the shift at the split, the most taken off it, where); null: not kept.</summary>
        public static List<string> SsTell = string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("PSX_SS_TELL")) ? null : new List<string>();
        public static int SsHalves; static readonly Dictionary<int, List<float[]>> ssOf = new Dictionary<int, List<float[]>>();
        const float SsMinM = 0.5f, SsSmoothM = 8f, SsOpenRun = 10f;   // (a metre more between the halves in 10 m)
        /// <summary>(tools) =1: at every split, not only at the halves in the list.</summary>
        public static bool SplitStraightAll = System.Environment.GetEnvironmentVariable("PSX_CITY_SPLITSTRAIGHTALL") == "1";
        /// <summary>Node * 100000 + half: where the shift is cured: 471 halves at 336 splits. Only where the county's pavement edge confirms it (the outer edge comes nearer by 20 cm or more in the mean and does not end over a metre inside), and where the two halves do not run into each other because of it. Elsewhere the half is drawn too narrow, and the old shift hid that. A list of names and no survey data.</summary>
        static readonly HashSet<long> ssGo = new HashSet<long>
        {
            76900424L, 79600440L, 79613135L, 81000447L, 88900497L, 88912605L, 89311394L, 95300533L, 95313924L, 96914273L, 112609110L, 113205363L, 113205365L, 119005328L,
            119005329L, 134605097L, 137500789L, 137520555L, 144705424L, 150603139L, 154513233L, 154514703L, 167807029L, 167807032L, 168205708L, 172812459L, 172820373L, 216701332L,
            216718606L, 239806267L, 239912042L, 239912043L, 244401520L, 261413881L, 261413882L, 296406490L, 296406491L, 306609060L, 306609061L, 310402006L, 310411568L, 315809592L,
            315815583L, 316709594L, 316709596L, 322902097L, 326511125L, 326516508L, 332502170L, 332507044L, 334502183L, 335806516L, 336102196L, 336105514L, 344203651L, 361913719L,
            361916549L, 379802589L, 395802756L, 396202765L, 396302762L, 396702765L, 402502826L, 402508611L, 404402844L, 419614871L, 421302995L, 423403004L, 432520667L, 436811051L,
            447603204L, 447603205L, 452003239L, 452003240L, 465711214L, 479903443L, 480403448L, 485503486L, 485503490L, 485803488L, 487514124L, 487514158L, 489703518L, 489703519L,
            496710389L, 499019841L, 500103603L, 500103606L, 504003636L, 504006226L, 504503639L, 504517572L, 505103643L, 506520200L, 506520201L, 507918707L, 507918708L, 508103670L,
            520506707L, 529303828L, 533817459L, 534503861L, 546303964L, 567804168L, 586004311L, 598413134L, 604104494L, 604718505L, 609817608L, 617712763L, 623605202L, 623614656L,
            624609125L, 629515042L, 631110286L, 631114805L, 638004783L, 638004784L, 638907252L, 639007252L, 647804876L, 649004909L, 652804934L, 655404955L, 655413476L, 668705083L,
            669505088L, 669520565L, 672911857L, 672914340L, 673512386L, 681505184L, 687713234L, 694016572L, 694605286L, 696005299L, 696010779L, 698405321L, 698405324L, 701805357L,
            704205370L, 704211213L, 706705394L, 708605409L, 708905411L, 708911046L, 709005412L, 709005413L, 709714443L, 709714444L, 710005420L, 710014443L, 710811148L, 713205448L,
            713220014L, 714105453L, 715514468L, 715705469L, 716605478L, 716605895L, 716705899L, 719805511L, 725005564L, 729305597L, 729405597L, 732316932L, 735307459L, 735307460L,
            736005655L, 737106309L, 737106310L, 737206306L, 737206738L, 737706142L, 737706145L, 739605699L, 739605700L, 740205698L, 740710285L, 740820545L, 740916903L, 740917387L,
            744114141L, 744706252L, 749305779L, 750505787L, 751205795L, 760511516L, 768708828L, 787906167L, 787909383L, 791307833L, 792006208L, 793512328L, 796310873L, 796311521L,
            796913771L, 796913774L, 798907770L, 798907774L, 799215094L, 803006320L, 803013970L, 805809457L, 805809459L, 808709024L, 817707828L, 817712000L, 821706544L, 821712078L,
            826806618L, 827006622L, 827013421L, 833016349L, 833016350L, 835206736L, 835207085L, 835506737L, 859507021L, 862407048L, 862419222L, 865507076L, 865507078L, 865607076L,
            865607078L, 867007087L, 867012478L, 872707849L, 872707850L, 873407330L, 873412464L, 876208975L, 876208977L, 880107203L, 880107204L, 880207203L, 880207204L, 880307206L,
            880407206L, 882408331L, 887013284L, 887407290L, 887409078L, 887507295L, 887516583L, 887707292L, 887707295L, 890107311L, 890110225L, 891707328L, 891712463L, 892811105L,
            901607426L, 903315044L, 907907480L, 908207483L, 908707487L, 908707488L, 914307541L, 921813438L, 925415291L, 938207732L, 941407760L, 941407767L, 941607761L, 941607764L,
            950307829L, 951707841L, 951707842L, 952607848L, 953107853L, 953107858L, 961507924L, 966018971L, 967607983L, 967616332L, 970417625L, 981808137L, 981908137L, 995219746L,
            995308287L, 995908289L, 995908291L, 996808299L, 999208317L, 999208318L, 1002510866L, 1013708454L, 1015708480L, 1015708986L, 1015909518L, 1027620785L, 1027620792L, 1032908828L,
            1033008835L, 1034108843L, 1034115003L, 1036108873L, 1037308905L, 1037308907L, 1037808891L, 1037908891L, 1038708906L, 1038708907L, 1047811235L, 1048709027L, 1050009050L, 1050009051L,
            1050809057L, 1051409074L, 1051409075L, 1053409093L, 1053409095L, 1053709095L, 1053720079L, 1057117026L, 1062309351L, 1062312234L, 1070409311L, 1078611319L, 1078611341L, 1087009519L,
            1087009520L, 1087509528L, 1087709529L, 1088712418L, 1089309546L, 1089320462L, 1092209590L, 1092209591L, 1097309655L, 1103609741L, 1115609999L, 1128810226L, 1131411072L, 1140617462L,
            1141910457L, 1142010457L, 1142010458L, 1148010540L, 1148017045L, 1150410579L, 1150410582L, 1150610579L, 1150610580L, 1159610750L, 1168210910L, 1169315485L, 1180716509L, 1191916628L,
            1193711394L, 1198613342L, 1235412129L, 1235612138L, 1252512437L, 1259312550L, 1259312551L, 1270112704L, 1273519882L, 1273519883L, 1285512876L, 1285512877L, 1285614112L, 1285614113L,
            1288312924L, 1288316619L, 1292912988L, 1302313125L, 1302413125L, 1305113264L, 1310013243L, 1310113243L, 1314013306L, 1314113306L, 1315313322L, 1315313324L, 1323813455L, 1323913455L,
            1325413490L, 1337316548L, 1337316550L, 1339313746L, 1340713773L, 1340713775L, 1347014258L, 1347014259L, 1349013926L, 1358314110L, 1358314655L, 1358514112L, 1358514113L, 1358814118L,
            1358814119L, 1358914118L, 1358914119L, 1360214142L, 1368714297L, 1368914300L, 1370614316L, 1371314320L, 1371314321L, 1373414344L, 1373414345L, 1391216810L, 1396514730L, 1402114871L,
            1402214873L, 1402314873L, 1403414893L, 1403414895L, 1406014930L, 1406014931L, 1406320627L, 1407214955L, 1407714960L, 1407714962L, 1407814960L, 1407814962L, 1412915037L, 1413415042L,
            1413420488L, 1413817229L, 1416715094L, 1428517485L, 1428815350L, 1428817484L, 1448316352L, 1473716077L, 1473720706L, 1480716179L, 1507616688L, 1525620086L, 1525620087L, 1537420214L,
            1543020530L, 1550217392L, 1550317392L, 1560117608L, 1561617625L, 1566019887L, 1566019888L, 1574620200L, 1574620201L, 1594018974L, 1606419896L, 1629018707L, 1629018708L, 1638620598L,
            1644618978L, 1645219072L, 1645219073L, 1647220764L, 1652920227L, 1705519880L, 1705819896L, 1713220084L, 1713220087L, 1718720227L, 1723720355L, 1724020348L, 1724020354L, 1730420518L,
            1732520585L, 1733020584L, 1733020585L, 1734120629L, 1734220629L, 1734420627L, 1929025057L, 1932025055L, 1932025056L
        };

        static bool StraightShift(CityMap map, System.Func<CityMap.Edge, int, int> partner, int node, CityMap.Edge C, CityMap.Edge O, float offC, float offO, float out1, float shift0, float len)
        {
            float S = Mathf.Abs(shift0); if (O == null || S < SsMinM || Mathf.Sign(shift0) != out1 || !SplitStraightAll && !ssGo.Contains(node * 100000L + C.index)) return false;   // (a half pulled in at a narrow road: as it was)
            if (CityMeshes.SurveyLanesOn && CityMeshes.SurveyJoinShift(C, node, shift0)) { ReShiftsPlanned++; SsTell?.Add($"{node}\te{C.index}\tplanned"); return true; }
            float lenT = Mathf.Max(0.5f, Mathf.Min(len, ShiftRunOn ? RoomAlongShift(map, partner, C, node) : RoomAlongFloor(map, partner, C, node, 1, true, len)));
            List<(CityMap.Edge e, bool fwd, float d0)> Chain(CityMap.Edge e, float upTo)
            {
                var l = new List<(CityMap.Edge, bool, float)>(4); int from = node; float d0 = 0f;
                for (int k = 0; k < 12; k++) { bool fwd = e.a == from; l.Add((e, fwd, d0)); d0 += e.length; if (d0 >= upTo) break; int far = fwd ? e.b : e.a, pi = partner(e, far); if (pi < 0) break; var p = map.edges[pi]; if (p == e || p.a == p.b) break; e = p; from = far; }
                return l;
            }
            var ch = Chain(C, lenT); var oth = Chain(O, lenT + 30f); var q = new List<Vector2>(128); foreach (var c in oth) for (float d = 0f; d <= c.e.length; d += 2f) q.Add(c.e.PointAt(c.fwd ? d : c.e.length - d));
            { var c = oth[oth.Count - 1]; q.Add(c.e.PointAt(c.fwd ? c.e.length : 0f)); }
            float share = Mathf.Abs(offC) + Mathf.Abs(offO) > 0.5f ? Mathf.Clamp(Mathf.Abs(offC) / (Mathf.Abs(offC) + Mathf.Abs(offO)), 0.2f, 0.8f) : 0.5f, cIn = share * ((out1 > 0f ? C.lmMinus : C.lmPlus) + (out1 > 0f == ((C.a == node) != (O.a == node)) ? O.lmMinus : O.lmPlus));   // this half's part of the two inner edges
            int m = Mathf.CeilToInt(lenT); var v = new float[m + 1]; var raw = new float[m + 1]; int j = 0, piece = 0; float most = 0f, at = 0f; float open = Mathf.Max(S, cIn), lenO = Mathf.Clamp(SsOpenRun * (open - S), 4f, 20f);
            for (int i = 0; i <= m; i++)
            {
                while (piece + 1 < ch.Count && i > ch[piece].d0 + ch[piece].e.length) piece++;
                var c = ch[piece]; float d = Mathf.Clamp(i - c.d0, 0f, c.e.length); var p = c.e.PointAt(c.fwd ? d : c.e.length - d); float best = float.MaxValue;
                for (int k = Mathf.Max(0, j - 8), hi = Mathf.Min(q.Count - 2, j + 12); k <= hi; k++) { var a = q[k]; var ab = q[k + 1] - a; float u = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude)), dd = (a + ab * u - p).sqrMagnitude; if (dd < best) { best = dd; j = k; } }
                float moved = q.Count > 1 ? Mathf.Sqrt(best) * share : 0f, was = S * (1f - Smooth(i / lenT)); raw[i] = Mathf.Lerp(S, open, Smooth(i / lenO)) - moved; v[i] = Mathf.Min(was, Mathf.Max(0f, raw[i])); if (was - v[i] > most) { most = was - v[i]; at = i; }
            }
            var r = new float[m + 1]; for (int i = 0; i <= m; i++) { int w = Mathf.Min(Mathf.FloorToInt(SsSmoothM), Mathf.Min(i, m - i)); float sum = 0f; for (int k = i - w; k <= i + w; k++) sum += v[k] - raw[k]; r[i] = Mathf.Max(0f, raw[i] + sum / (2 * w + 1)); }   // (only the changeovers are rounded. Rounding the whole pushed both halves out by half a metre where they leave the node: North Tryon's yellow lines jogged round the nose, n10922)
            float sg = Mathf.Sign(shift0); for (int k = 0; k < ch.Count; k++)
            {
                var c = ch[k]; if (k > 0) { var b = ch[k - 1]; if (b.fwd != c.fwd) sg = -sg; }   // the shift in this piece's own frame
                int n = Mathf.Max(1, Mathf.CeilToInt(c.e.length)); var a = new float[n + 1]; for (int i = 0; i <= n; i++) { float s = c.e.length * i / n, d = Mathf.Max(0f, c.d0 + (c.fwd ? s : c.e.length - s)); if (d >= m) continue; int k0 = Mathf.FloorToInt(d); a[i] = sg * Mathf.Lerp(r[k0], r[Mathf.Min(m, k0 + 1)], d - k0); }
                if (!ssOf.TryGetValue(c.e.index, out var l)) ssOf[c.e.index] = l = new List<float[]>(2); l.Add(a);
            }
            SsHalves++; SsTell?.Add(System.FormattableString.Invariant($"{node}\te{C.index}\t{shift0:0.00}\t{most:0.00}\t{at:0}\t{lenT:0}\t{C.name}")); return true;
        }
        static CityMap.Edge OtherHalf(CityMap map, in Split sp, int c) { int i = c == 0 ? sp.b : sp.a; if (i < 0 || i >= map.edges.Length) return null; var e = map.edges[i]; return e.a == sp.node || e.b == sp.node ? e : null; }
        /// <summary>One profile an edge: where both its ends are splits, the larger shift at each place.</summary>
        static void StraightFlush(CityMap map, List<Ease>[] add)
        {
            foreach (var kv in ssOf)
            {
                var a = kv.Value[0]; for (int k = 1; k < kv.Value.Count; k++) { var b = kv.Value[k]; for (int i = 0; i < a.Length && i < b.Length; i++) if (Mathf.Abs(b[i]) > Mathf.Abs(a[i])) a[i] = b[i]; }
                float L = map.edges[kv.Key].length; (add[kv.Key] ??= new List<Ease>(2)).Add(new Ease { shift = true, fromA = true, dw = 1f, len = L + 1f, d0 = 0f, prof = a, profD0 = 0f, profDs = L / (a.Length - 1), tag = -(4000000L + kv.Key) });
            }
            { string tf = SsTell != null ? System.Environment.GetEnvironmentVariable("PSX_SS_TELL") : null; if (!string.IsNullOrEmpty(tf)) System.IO.File.WriteAllLines(tf, SsTell); }
            if (SsHalves > 0) Debug.Log($"[City] LANES 143: {SsHalves} halves leave a wide road on a straight outer edge"); ssOf.Clear();
        }
    }
}
