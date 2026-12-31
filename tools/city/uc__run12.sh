# uc/_run12.sh TAG LIST DATA NUMBER : compile when needed, bake a list of tiles, count the open seams. Starts nothing and stops while the owner plays (lowbn.sh, gx145.ps1)
cd /c/Users/mcgee/PSXWork/ground/j145; MORE="PSX_CITY_TREEPOINTS=1|PSX_CITY_TRACEDSTALLS=1|PSX_CITY_PAINTSEAM=1" LI=${2:-listAL9.txt} DA=${3:-data119} bash uc/owbake.sh $1 ${4:-225a} > uc/$1.run 2>&1
if grep -q "NOT COMPILED\|OWNER PLAYS" uc/$1.run uc/$1.log; then echo "STOPPED, the tiles in $1 are the OLD ones:"; grep -h "error CS\|NOT COMPILED\|OWNER PLAYS" uc/$1.run uc/$1.log | head -5 | cut -c1-300; exit 1; fi
grep "FAILED\|DONE" "D:/Claude Code/scratch_1224/ground/t145/$1/$1.log" | head -4 | cut -c1-200; . ./lowbn.sh >/dev/null; [ "${3:-data119}" = data121 ] && export OWROAD=tryon
py -3 -W ignore uc/seams.py "D:/Claude Code/scratch_1224/ground/t145/$1" ${2:-listAL9.txt}; date '+%d %H:%M'; echo BAKED
