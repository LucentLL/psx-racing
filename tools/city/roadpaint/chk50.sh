# chk50.sh WAYSTAG RACETAG : the checks of chk40.sh at the fifth ten places and their neighbors, parked cars and barred turns over all
export OUTJ=C:/Users/mcgee/PSXWork/ground/j145/t3/gate/outlines145.json IPL="D:/Claude Code/scratch_1224/batch1/root50/CityPlan/charlotte_islandplan.bytes" MSYS2_ARG_CONV_EXCL="*"; X="D:/Claude Code/scratch_1224/batch1"; S=C:/Users/mcgee/PSXWork/lanes145/sim; K="$X/root50"; CP=${3:-cp50.bytes}; export PAINT_ZONES="$K/traces"
echo "== car lanes against the photo's lanes"; py -3 lanetrk.py $S/$1/ways.txt "$K/traces" SP SPe SPw KS KSe KSw KT KTe KTw WD WDe WDw WQ WQe WQw WE WEe AR ARe ARw TM TMe TMw CQ CQe TZ TZe TZw RS RSw RSe SO SOw SL SLw SLe CP EB CS CSa PK PKw PKe WN 2>&1 | tail -60 | cut -c1-170
echo "== wheels against curbs and islands"; py -3 waychk.py $S/$1/ways.txt SP:-3449:3235:70 KS:-3543:3131:70 KT:-3853:3346:75 WD:-4017:3270:80 WQ:-4163:3203:80 WE:-3738:2913:80 AR:-3131:3536:60 TM:-3833:2802:80 CQ:-3120:3833:60 TZ:-4444:2956:90 RS:-3354:3335:90 SO:-3209:3459:70 SL:-2971:3683:90 CP:-3185:3881:80 EB:-3631:3013:80 PK:-3696:3417:80
echo "== parked cars"; py -3 parkchk.py $S/$1/ways.txt $CP | tail -12 | cut -c1-160
echo "== turns over islands"; py -3 noturn.py $S/$1/ways.txt "$K/CityPlan/charlotte_islandplan.bytes" ntx50.bytes nt10.bytes | tail -6 | cut -c1-200
[ -n "$2" ] && { echo "== rivals"; NEAR=3 CP=$CP py -3 racechk.py $S/$2/d "$K/Assets/PSXRacing/Resources/charlotte_paintplan.bytes" "$K/CityPlan/charlotte_islandplan.bytes" rc50.tsv 2>&1 | tail -30 | cut -c1-200; }
date +%H:%M
