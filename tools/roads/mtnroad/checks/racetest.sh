# racetest.sh <tag> <matrix> [seconds] : ordinary races of 7 rivals in sbA, no card (RacePlayCheck), before | after by the arm C0 | C1
S="/d/Claude Code/sandboxes/sbA"; W=/c/Users/mcgee/PSXWork/mtnroads; T=$1; grep -q MTNROADS "$S/AGENT_LOCK.txt" || exit 1; mkdir -p $W/drive/race
cp $W/drive/AIDriver_sbA.cs "$S/Assets/PSXRacing/Scripts/AIDriver.cs"; cp $W/drive/RacePlayCheck_sbA.cs "$S/Assets/PSXRacing/Editor/RacePlayCheck.cs"; rm -f "$S/PSXRacing_race_play_check.txt" "$S/PSXRacing_race_matrix.txt"
export PSX_RACE_MATRIX="$2"; powershell -NoProfile -ExecutionPolicy Bypass -File $W/runA.ps1 -Method PSXRacing.EditorTools.RacePlayCheck.Run -Stage GillespieGap -Log race_$T.log -Max ${MAX:-60} -Extra "PSX_RACE_FIELD=8;PSX_RACE_SECONDS=${3:-150};PSX_RACE_HOUR=noon;PSX_EDITION=ALL" 2>&1 | tail -2
cp "$S/PSXRacing_race_play_check.txt" $W/drive/race/$T.txt; cp "$S/PSXRacing_race_matrix.txt" $W/drive/race/${T}_matrix.txt; cp $W/drive/RacePlayCheck_sbA_before.cs "$S/Assets/PSXRacing/Editor/RacePlayCheck.cs"
grep "TABLE\|STREET venue" $W/drive/race/$T*.txt | cut -c1-700; echo "== race test $T done $(date +%H:%M)"
