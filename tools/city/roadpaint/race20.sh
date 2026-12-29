# race.sh tag bin root(or -) paint own(1 = needed for racechk: without it the lane offset is guessed) : the rivals' roads of every city race (AIRoadDump), one CSV each in sim/<tag>/d
T=$1; B=$2; R=$3; O="C:\\Users\\mcgee\\PSXWork\\lanes145\\sim\\$T"; mkdir -p /c/Users/mcgee/PSXWork/lanes145/sim/$T/d
BD='C:\Users\mcgee\AppData\Local\Temp\claude\be91fcb74e64226b\40ca151a-c5be-4aaa-9ea2-b8dd0e7c98a9\scratchpad\pc144\bakedata;D:\Claude Code\wt\lanes1224'
[ "$R" = "-" ] && RR="$BD" || RR="D:\\Claude Code\\scratch_1224\\batch1\\$R;$BD"
S=""; [ "$4" = 1 ] && S="PSX_CITY_PAINTPLAN=1;PSX_CITY_ISLANDPLAN=1;PSX_CITY_MEDIANSOLID=1;PSX_CITY_MEND=1;PSX_CITY_LOOSEEND=1;PSX_CITY_NOTCH=1;PSX_CITY_MASKEDGE=1;PSX_CITY_SPLITWEDGE=1;PSX_CITY_MOUTHSEAT=1;PSX_CITY_SIGNAMED=1;PSX_CITY_MOUTHLANE=1;PSX_CITY_ONEMOUTH=0;PSX_CITY_OUTLINE145=1;PSX_CITY_CURBPARK=1;"
powershell -NoProfile -ExecutionPolicy Bypass -File sim5.ps1 -Tag $T -Bin $B -Roots "$RR" -Method AIRoadDump.Run -Extra "${S}CITYSIM_LOADALL=1;PSX_PATH_DUMP_OWN=${5:-0};PSX_PATH_DUMP=$O\\d" | tail -3
ls /c/Users/mcgee/PSXWork/lanes145/sim/$T/d | wc -l; grep "AIRoadDump\|^E " /c/Users/mcgee/PSXWork/lanes145/sim/$T/u.log | cut -c1-200 | tail -4; date +%H:%M
