# run50.sh TAG : root50 (fifth ten): lane sets are in lp50_c -> traffic without the plan -> shift onto the photo's lanes -> traffic with the shift -> jumps, lanes against the photo
export MSYS2_ARG_CONV_EXCL="*"; X="D:/Claude Code/scratch_1224/batch1/root50"; export R="$X/Assets/PSXRacing/Resources"; export PAINT_ZONES="$X/traces"; S=C:/Users/mcgee/PSXWork/lanes145/sim
FR="SP SPe SPw KS KSe KSw KT KTe KTw WD WDe WDw WQ WQe WQw WE WEe AR ARe ARw TM TMe TMw CQ CQe TZ TZe TZw RS SO SL CP"
if [ "$2" != b ]; then cp lp50_c.bytes "$R/charlotte_laneplan_read.bytes"; RT=root50 CF=cars50.txt sh cars10.sh $1a cs_m110 0 > $1a.log 2>&1
EQ=1 COSM=.93 FAR=4.3 FEW=1 py -3 armshift.py $S/$1a/ways.txt "$R/charlotte_city.bytes" lp50_c.bytes "$X/traces" lp50_d.bytes $(cat ids50.txt) > as50.txt 2>&1; tail -3 as50.txt | cut -c1-200; fi
[ -f hand50.sh ] && sh hand50.sh || cp lp50_d.bytes lp50_e.bytes; cp lp50_e.bytes "$R/charlotte_laneplan_read.bytes"
RT=root50 CF=cars50.txt sh cars10.sh $1b cs_m110 0 > $1b.log 2>&1
py -3 lanejump.py $S/$1b/ways.txt "$R/charlotte_city.bytes" 0.3 $(cat ids50.txt) > jump50.txt; wc -l jump50.txt
py -3 lanetrk.py $S/$1b/ways.txt "$X/traces" $FR > trk50.txt 2>&1; py -3 cntlan.py $S/$1b/ways.txt "$R/charlotte_city.bytes" lp50_e.bytes "$X/traces" $(cat ids50.txt) > cntlan50.txt 2>&1
date +%H:%M
