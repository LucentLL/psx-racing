# final30.sh : root30 with lp30_e: parked cars, traffic, checks; the races come in their own call
export MSYS2_ARG_CONV_EXCL="*"; X="D:/Claude Code/scratch_1224/batch1/root30"; R="$X/Assets/PSXRacing/Resources"; export PAINT_ZONES="$X/traces"; S=C:/Users/mcgee/PSXWork/lanes145/sim
cp lp30_e.bytes "$R/charlotte_laneplan_read.bytes"
CTR="$R/charlotte_curbtrace.bytes" py -3 curbpark.py "$R/charlotte_city.bytes" "$R/charlotte_laneplan_read.bytes" "$X/CityPlan/charlotte_islandplan.bytes" parkall.txt cp30.bytes tmp/parking30.tsv > cp30.txt 2>&1; tail -1 cp30.txt; cp cp30.bytes "$R/charlotte_curbpark.bytes"
RT=root30 CF=cars_all30.txt sh cars10.sh cg_t30i cs_m107 1 "PSX_CITY_CURBPARK=1;" > cg_t30i.log 2>&1
sh chk30.sh cg_t30i > chk30i.txt 2>&1; grep "over a curb or island [1-9]\|through a\|over an island\|  L (\|  W (" chk30i.txt
