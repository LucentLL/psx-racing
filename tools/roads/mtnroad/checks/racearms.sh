# racearms.sh <tag> <seeds...> : the three arms (none | cures | cures + the last limit within 3 s) over the seeds given, no card. May be ended at any moment: what sbA's file holds is harvested first, only missing races are driven
W=$PSX_MTN_WORK; S="$PSX_MTN_SANDBOX"; T=$1; shift; O=$W/drive/race/${T}_matrix.txt; cd $W; mkdir -p drive/race; touch $O; grep -q MTNROADS "$S/AGENT_LOCK.txt" || exit 1
while [ -f $W/HOLDRACES ]; do sleep 10; done
harvest() { [ -s "$S/PSXRacing_race_matrix.txt" ] && [ -f $W/drive/race/$T.owner ] && { cat "$S/PSXRacing_race_matrix.txt" >> $O; rm -f "$S/PSXRacing_race_matrix.txt"; }; }
harvest
for q in $*; do M=""; for a in C0 C1 C3; do grep -q "^STREET.*seed=$q .*arm=$a\b\|^STREET.*arm=$a .*seed=$q\b" $O || M="$M;GillespieGap:HEAVY:$q::$a"; done
  [ -z "$M" ] && { echo "seed $q there"; continue; }
  cp $W/drive/AIDriver_sbA.cs "$S/Assets/PSXRacing/Scripts/AIDriver.cs"; cp $W/drive/RacePlayCheck_sbA.cs "$S/Assets/PSXRacing/Editor/RacePlayCheck.cs"; rm -f "$S/PSXRacing_race_play_check.txt" "$S/PSXRacing_race_matrix.txt"; touch drive/race/$T.owner
  bash py.sh scenelist.py; export PSX_RACE_MATRIX="${M#;}"; echo "seed $q: $PSX_RACE_MATRIX $(date +%H:%M:%S)"; powershell -NoProfile -ExecutionPolicy Bypass -File $W/runA.ps1 -Method PSXRacing.EditorTools.RacePlayCheck.Run -Stage GillespieGap -Log race_$T$q.log -Max 25 -Extra "PSX_RACE_FIELD=8;PSX_RACE_SECONDS=150;PSX_RACE_HOUR=noon;PSX_EDITION=ALL" 2>&1 | tail -2; cat "$S/PSXRacing_race_play_check.txt" >> drive/race/${T}_full$q.txt 2>/dev/null; harvest
  grep -c "^STREET" $O; done
rm -f drive/race/$T.owner; echo "== arms $T done $(date +%H:%M:%S)"
