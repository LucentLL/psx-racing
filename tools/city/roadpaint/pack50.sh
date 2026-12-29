# pack50.sh TAG LANEPLAN : the package of the fifty: paint, crosswalk records, parked cars, traffic with the plan, checks
export OUTJ=C:/Users/mcgee/PSXWork/ground/j145/t3/gate/outlines145.json MSYS2_ARG_CONV_EXCL="*"; X="D:/Claude Code/scratch_1224/batch1/root50"; export R="$X/Assets/PSXRacing/Resources" PAINT_ZONES="$X/traces"; S=C:/Users/mcgee/PSXWork/lanes145/sim
cp $2 "$R/charlotte_laneplan_read.bytes"; cp "$X/traces/chains6.txt" tmp/ch50.txt; cp "$X/traces/curbs6.txt" tmp/cu50.txt
sh mk50.sh root50 > mk50.log 2>&1; tail -2 mk50.log
py -3 cwset.py "$R/charlotte_city.bytes" cw40.bytes "$X/traces" cw50.bytes SP:11254 KS:13344 KT:12849 WD:14264 WQ:11372 WE:7424 AR:15032 TM:869 CQ:10918 TZ:14111 > cw50.txt 2>&1; tail -1 cw50.txt; cp cw50.bytes "$R/charlotte_crosswalks.bytes"
PAINT_ZONES=C:/Users/mcgee/PSXWork/lanes145/paint/b1 py -3 parkf.py "$R/charlotte_city.bytes" parking50.txt parking50p.txt | tail -1
cat parking20.txt parking30p.txt parking40p.txt parking50p.txt > parkall50.txt
CTR="$R/charlotte_curbtrace.bytes" py -3 curbpark.py "$R/charlotte_city.bytes" "$R/charlotte_laneplan_read.bytes" "$X/CityPlan/charlotte_islandplan.bytes" parkall50.txt cp50.bytes tmp/parking50.tsv > cp50.txt 2>&1; tail -12 cp50.txt; cp cp50.bytes "$R/charlotte_curbpark.bytes"
cat cars20.txt cars30.txt cars40.txt cars50.txt | sort -un > cars_all50.txt
RT=root50 CF=cars_all50.txt sh cars10.sh $1 cs_m110 1 "PSX_CITY_CURBPARK=1;" > $1.log 2>&1; tail -1 $1.log
py -3 lanejump.py $S/$1/ways.txt "$R/charlotte_city.bytes" 0.3 $(cat ids50.txt) > jump50.txt
sh chk50.sh $1 > chk50.txt 2>&1; date +%H:%M
