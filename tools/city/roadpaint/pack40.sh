# pack40.sh TAG : the package of the forty: paint, crosswalk records, parked cars, traffic with the plan, checks
export OUTJ=C:/Users/mcgee/PSXWork/ground/j145/t3/gate/outlines145.json MSYS2_ARG_CONV_EXCL="*"; X="D:/Claude Code/scratch_1224/batch1/root40"; export R="$X/Assets/PSXRacing/Resources" PAINT_ZONES="$X/traces"; S=C:/Users/mcgee/PSXWork/lanes145/sim
cp C:/Users/mcgee/PSXWork/medians145/kit43/Assets/PSXRacing/Resources/charlotte_curbtrace.bytes "$R/"; date +%H:%M; cp lp40_h.bytes "$R/charlotte_laneplan_read.bytes"
sh mk40.sh root40 > mk40.log 2>&1; tail -2 mk40.log
py -3 cwset.py "$R/charlotte_city.bytes" cw30.bytes "$X/traces" cw40.bytes B7:1529 B8:1236 B9:960 C9:958 D4:7921 MD:978,2270 PK:12848 SL:1329,1330 SO:4970 RS:4971 > cw40.txt 2>&1; tail -1 cw40.txt; cp cw40.bytes "$R/charlotte_crosswalks.bytes"
PAINT_ZONES=C:/Users/mcgee/PSXWork/lanes145/paint/b1 py -3 parkf.py "$R/charlotte_city.bytes" parking40.txt parking40p.txt | tail -1
cat parking20.txt parking30p.txt parking40p.txt > parkall40.txt
CTR="$R/charlotte_curbtrace.bytes" py -3 curbpark.py "$R/charlotte_city.bytes" "$R/charlotte_laneplan_read.bytes" "$X/CityPlan/charlotte_islandplan.bytes" parkall40.txt cp40.bytes tmp/parking40.tsv > cp40.txt 2>&1; tail -12 cp40.txt; cp cp40.bytes "$R/charlotte_curbpark.bytes"
cat cars20.txt cars30.txt cars40.txt | sort -un > cars_all40.txt
RT=root40 CF=cars_all40.txt sh cars10.sh $1 cs_m110 1 "PSX_CITY_CURBPARK=1;" > $1.log 2>&1; tail -1 $1.log
py -3 lanejump.py $S/$1/ways.txt "$R/charlotte_city.bytes" 0.3 $(cat ids40.txt) > jump40.txt
sh chk40.sh $1 > chk40.txt 2>&1; date +%H:%M
