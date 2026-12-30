cd "/d/Claude Code/scratch_1224/lanes"; export MSYS2_ARG_CONV_EXCL='*'
. ./stopif.sh; RT='..\lanes\lap7c;D:\Claude Code\scratch_1224\batch1\ten' CF=cars_l7c.txt sh cars10.sh l7d cs_m135 1 "PSX_CITY_TURNSREAD=1;" > tmp/l7d.log 2>&1; echo "A done $(date +%H:%M)"
. ./stopif.sh; RT='..\lanes\lap7c;D:\Claude Code\scratch_1224\batch1\ten' CF=cars_l7c.txt sh cars10.sh l7e cs_m135 1 "PSX_CITY_TURNSREAD=1;PSX_CITY_MEASURES=C:\\Users\\mcgee\\PSXWork\\ground\\j145\\uc\\nomeasures.txt;" > tmp/l7e.log 2>&1; echo "B done $(date +%H:%M)"
md5sum /c/Users/mcgee/PSXWork/lanes145/sim/l7d/ways.txt /c/Users/mcgee/PSXWork/lanes145/sim/l7e/ways.txt; grep -h "\[Profile\]\|laid from the" /c/Users/mcgee/PSXWork/lanes145/sim/l7d/u.log | sort -u | cut -c1-240 | head -30
