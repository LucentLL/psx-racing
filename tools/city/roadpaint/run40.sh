# run40.sh TAG : root40: lane sets -> traffic without the plan -> shift onto the photo's lanes -> traffic with the shift -> jumps and lanes
export MSYS2_ARG_CONV_EXCL="*"; X="D:/Claude Code/scratch_1224/batch1/root40"; export R="$X/Assets/PSXRacing/Resources"; export PAINT_ZONES="$X/traces"; S=C:/Users/mcgee/PSXWork/lanes145/sim
cp C:/Users/mcgee/PSXWork/lanes145/paint/b1/zones.json C:/Users/mcgee/PSXWork/lanes145/paint/b1/tracks.txt "$X/traces/"
py -3 ln40.py lp40_base.bytes "$R/charlotte_city.bytes" lp40_a.bytes && cp lp40_a.bytes "$R/charlotte_laneplan_read.bytes"
RT=root40 CF=cars40.txt sh cars10.sh $1a cs_m110 0 > $1a.log 2>&1
EQ=1 LIM="$LIM40" py -3 armshift.py $S/$1a/ways.txt "$R/charlotte_city.bytes" lp40_a.bytes "$X/traces" lp40_b.bytes $(cat ids40.txt) > as40.txt 2>&1
[ -f hand40.sh ] && sh hand40.sh || cp lp40_b.bytes lp40_c.bytes; cp lp40_c.bytes "$R/charlotte_laneplan_read.bytes"
RT=root40 CF=cars40.txt sh cars10.sh $1b cs_m110 0 > $1b.log 2>&1
py -3 lanejump.py $S/$1b/ways.txt "$R/charlotte_city.bytes" 0.3 $(cat ids40.txt) > jump40.txt
py -3 lanetrk.py $S/$1b/ways.txt "$X/traces" B7 B7w B7e B8 B8w B8e B9 B9w B9e C9 C9w C9e D4 D4w D4e MD MDw MDe MDw2 MDe2 PK PKw PKe SL SLw SLe SO SOw RS RSw RSe C4 BM B4 W4 W4e CSa CS SB T9 T9e TN > trk40.txt 2>&1
date +%H:%M
