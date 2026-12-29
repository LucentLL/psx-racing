# go30.sh TAG : lane sets -> traffic without the plan -> shift onto the photo -> by hand -> pack30.sh (paint, crosswalks, parked cars, traffic with the plan, checks)
export MSYS2_ARG_CONV_EXCL="*"; X="D:/Claude Code/scratch_1224/batch1/root30"; export R="$X/Assets/PSXRacing/Resources"; export PAINT_ZONES="$X/traces"; S=C:/Users/mcgee/PSXWork/lanes145/sim
cp C:/Users/mcgee/PSXWork/lanes145/paint/b1/zones.json C:/Users/mcgee/PSXWork/lanes145/paint/b1/tracks.txt "$X/traces/"
py -3 ln30.py lp30_base.bytes "$R/charlotte_city.bytes" lp30_a.bytes && cp lp30_a.bytes "$R/charlotte_laneplan_read.bytes"
RT=root30 CF=cars30.txt sh cars10.sh $1a cs_m105 0 > $1a.log 2>&1
EQ=1 LIM="621:178:264" py -3 armshift.py $S/$1a/ways.txt "$R/charlotte_city.bytes" lp30_a.bytes "$X/traces" lp30_b.bytes $(cat ids30.txt) > as30.txt 2>&1
sh hand30.sh; sh pack30.sh $1b
