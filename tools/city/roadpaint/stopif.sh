# . ./stopif.sh : ends the chain that calls it when the owner plays
grep -qs "OWNER PLAYS" /c/Users/mcgee/PSXLab/EDITOR_CARD_LOCK.txt /c/Users/mcgee/PSXLab/EXE_LOCK.txt && { echo "CHAIN ENDED $(date +%H:%M:%S): the owner plays"; exit 99; }
