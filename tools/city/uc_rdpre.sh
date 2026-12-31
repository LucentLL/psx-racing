# uc/rdpre.sh ROAD DATA BASE PLAN S0 S1 : before rdstep.sh: legs at the signals, islands, surfaces solved (-> WD/al2p). ROAD = a name in uc/ow.py (tryon ..)
cd /c/Users/mcgee/PSXWork/ground/j145; . ./lowbn.sh; export PYTHONIOENCODING=utf-8 OWROAD=$1; T="D:/Claude Code/scratch_1224/ground/t145"; W=$(py -3 -c "import sys;sys.path[:0]=['uc','.'];import ow;print(ow.WD)" | tr -d '\r'); mkdir -p ${W}al2p
[ -f ${W}al_isl.json ] || py -3 -W ignore uc/alisl.py "$T/$3/CityPlan/charlotte_islandplan.bytes" ${W}al_islandplan.bytes $5 $6 > ${W}al_isl.log 2>&1   # (the first time: the main road's islands, which the leg program reads)
py -3 -W ignore uc/legs.py "$T/$2" $4 C:/Users/mcgee/PSXWork/tiles144f ${W}legs.json ${W}legs_shared.json > ${W}legs.log 2>&1 || { tail -3 ${W}legs.log; exit 1; }
py -3 -W ignore uc/alisl.py "$T/$3/CityPlan/charlotte_islandplan.bytes" ${W}al_islandplan.bytes $5 $6 > ${W}al_isl.log 2>&1 || { tail -3 ${W}al_isl.log; exit 1; }
py -3 -W ignore uc/al2.py "$T/$2" $4 ${W}al2p > ${W}al2p.log 2>&1 || { tail -3 ${W}al2p.log; exit 1; }
grep "surfaces\|REFUSED\|LEG " ${W}al2p.log | cut -c1-200; echo PRE READY
