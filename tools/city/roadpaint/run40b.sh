# run40b.sh TAG : lp40_c (shift + hand edits) -> traffic -> jumps, lanes against the photo's
export MSYS2_ARG_CONV_EXCL="*"; X="D:/Claude Code/scratch_1224/batch1/root40"; export R="$X/Assets/PSXRacing/Resources"; export PAINT_ZONES="$X/traces"; S=C:/Users/mcgee/PSXWork/lanes145/sim
[ -f hand40.sh ] && sh hand40.sh || cp lp40_b2.bytes lp40_c.bytes; cp lp40_c.bytes "$R/charlotte_laneplan_read.bytes"
RT=root40 CF=cars40.txt sh cars10.sh $1 cs_m110 0 > $1.log 2>&1
py -3 lanejump.py $S/$1/ways.txt "$R/charlotte_city.bytes" 0.3 $(cat ids40.txt) > jump40.txt
py -3 lanetrk.py $S/$1/ways.txt "$X/traces" B7 B7w B7e B8 B8w B8e B9 B9w B9e C9 C9w C9e D4 D4w D4e MD MDw MDe MDw2 MDe2 PK PKw PKe SL SLw SLe SO SOw RS RSw RSe C4 BM B4 W4 W4e CSa CS SB T9 T9e TN > trk40.txt 2>&1
date +%H:%M
