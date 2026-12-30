# chk20.sh WAYSTAG RACETAG [CURBPARK.bytes] : all checks of the traffic and the rivals at the twenty places (root20): lanes against the photo's, wheels against curbs and islands, parked cars, races, barred turns, the street file
export MSYS2_ARG_CONV_EXCL='*'; X="D:/Claude Code/scratch_1224/batch1"; S=C:/Users/mcgee/PSXWork/lanes145/sim; K="$X/root20"; CP=${3:-cp20.bytes}; export PAINT_ZONES="$K/traces"
echo "== car lanes against the photo's lanes"; py -3 lanetrk.py $S/$1/ways.txt "$K/traces" LV LVw BV BVw BVe GS GSw GSe MO MOw MOe SC SCe WNw TN TNw TNe TE TEw TEe TH THw THe LD LDw LDe MK T3 T4 TT T5 T6 T8 T9 BL CA MC LR SB CS ST CP EB UC HX 2>&1 | tail -45 | cut -c1-170
echo "== wheels against curbs and islands"; py -3 waychk.py $S/$1/ways.txt LV:-2708:4403:75 BV:-2804:4323:80 GS:-2902:4222:90 MO:-3049:4043:95 SC:-3129:3945:60 WN:-3447:3570:40 TN:-1708:5257:60 TE:-1623:5331:90 TH:-1411:5535:120 LD:-1312:5624:95 MK:-2610:4486:75 T3:-2511:4568:60 T4:-2413:4651:60 TT:-2310:4739:65 T5:-2205:4828:60 T6:-2105:4914:60 BL:-3373:3658:60 CA:-3291:3755:50 T8:-1914:5078:60 T9:-1816:5163:60 2>&1 | cut -c1-200
echo "== parked cars"; py -3 parkchk.py $S/$1/ways.txt $CP | tail -12 | cut -c1-160
echo "== turns over islands"; py -3 noturn.py $S/$1/ways.txt "$K/CityPlan/charlotte_islandplan.bytes" ntx.bytes nt10.bytes | tail -6 | cut -c1-200
[ -n "$2" ] && { echo "== rivals"; CP=$CP py -3 racechk.py $S/$2/d "$K/Assets/PSXRacing/Resources/charlotte_paintplan.bytes" "$K/CityPlan/charlotte_islandplan.bytes" rc20.tsv 2>&1 | tail -30 | cut -c1-200; }
date +%H:%M
