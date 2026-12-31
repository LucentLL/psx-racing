# uc/alpre.sh DATA BASE : before alstep.sh, whenever MEDIANS' rings or the legs change: the side legs of the signals, the islands as traced, the surfaces solved (-> uc/ow117/al2p)
cd /c/Users/mcgee/PSXWork/ground/j145; . ./lowbn.sh; export PYTHONIOENCODING=utf-8 OWEND=4300; T="D:/Claude Code/scratch_1224/ground/t145"
py -3 -W ignore uc/legs.py "$T/$1" uc/ow117/plan_a2.json C:/Users/mcgee/PSXWork/tiles144f uc/ow117/legs.json uc/ow117/legs_shared.json > uc/ow117/legs.log 2>&1 || { tail -3 uc/ow117/legs.log; exit 1; }
py -3 -W ignore uc/alisl.py "$T/$2/CityPlan/charlotte_islandplan.bytes" uc/ow117/al_islandplan.bytes 800.6 4004 > uc/ow117/al_isl.log 2>&1 || { tail -3 uc/ow117/al_isl.log; exit 1; }
py -3 -W ignore uc/al2.py "$T/$1" uc/ow117/plan_a2.json uc/ow117/al2p > uc/ow117/al2p.log 2>&1 || { tail -3 uc/ow117/al2p.log; exit 1; }
grep "surfaces\|REFUSED\|LEG " uc/ow117/al2p.log | cut -c1-200; echo PRE READY
