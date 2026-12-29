# pack30.sh TAG : the package of the thirty: paint, crosswalk records, parked cars, traffic with the plan, checks
export OUTJ=C:/Users/mcgee/PSXWork/ground/j145/t3/gate/outlines145.json MSYS2_ARG_CONV_EXCL="*"; X="D:/Claude Code/scratch_1224/batch1/root30"; export R="$X/Assets/PSXRacing/Resources" PAINT_ZONES="$X/traces"; S=C:/Users/mcgee/PSXWork/lanes145/sim
date +%H:%M; cp C:/Users/mcgee/PSXWork/batch1/from_medians/charlotte_islandplan_ip32.bytes "$X/CityPlan/charlotte_islandplan.bytes"; cp lp30_d.bytes "$R/charlotte_laneplan_read.bytes"
sh mk30.sh root30 > mk30.log 2>&1; tail -2 mk30.log
py -3 cwset.py "$R/charlotte_city.bytes" "D:/Claude Code/scratch_1224/batch1/root20/Assets/PSXRacing/Resources/charlotte_crosswalks.bytes" "$X/traces" cw30.bytes C4:4070 CM:1335 B4:1620 B3:1621 BM:4872 W4:7501,7651,7652 WT:1219,7741 B5:1097 W5:1220,5011 B6:2307 > cw30.txt 2>&1; tail -1 cw30.txt; cp cw30.bytes "$R/charlotte_crosswalks.bytes"
cat parking20.txt parking30p.txt > parkall.txt
CTR="$R/charlotte_curbtrace.bytes" py -3 curbpark.py "$R/charlotte_city.bytes" "$R/charlotte_laneplan_read.bytes" "$X/CityPlan/charlotte_islandplan.bytes" parkall.txt cp30.bytes tmp/parking30.tsv > cp30.txt 2>&1; tail -12 cp30.txt; cp cp30.bytes "$R/charlotte_curbpark.bytes"
cat cars20.txt cars30.txt | sort -un > cars_all30.txt
RT=root30 CF=cars_all30.txt sh cars10.sh $1 cs_m106 1 "PSX_CITY_CURBPARK=1;" > $1.log 2>&1; tail -1 $1.log
py -3 lanejump.py $S/$1/ways.txt "$R/charlotte_city.bytes" 0.3 $(cat ids30.txt) > jump30.txt
sh chk30.sh $1 > chk30.txt 2>&1; date +%H:%M
