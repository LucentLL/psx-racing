# one process; ends itself when a lock says that the owner plays (goes on from the .part file next time)
cd /c/Users/mcgee/PSXWork/ground/j145; . ./lowme.sh
py -3 -W ignore uc/missingside.py "D:/Claude Code/scratch_1224/ground/t145/data102" uc/missing_side_streets.tsv > uc/missingside.log 2>&1 & P=$!
while kill -0 $P 2>/dev/null; do if grep -qi "owner plays" /c/Users/mcgee/PSXLab/EXE_LOCK.txt /c/Users/mcgee/PSXLab/AGENT_LOCK.txt /c/Users/mcgee/PSXLab/EDITOR_CARD_LOCK.txt; then taskkill //PID $(ps -W | awk -v p=$P '$1==p{print $4}') //T //F; echo "stopped: owner plays"; fi; sleep 3; done; tail -2 uc/missingside.log
