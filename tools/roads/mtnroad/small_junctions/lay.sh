# lay.sh <game stage> <file prefix> <art folder> <joined wide.json> <n> <trace:k> ... : a stage with its laid places: copy, type check, build, tree sheets, every place against its own file, views (software renderer) from autocams.py
G=$1; P=$2; A=$3; J=$4; N=$5; shift 5; if [ "$J" = jn/lure1.json ]; then J=jn/lure2.json; set -- lu0:22 lu3530:22 lc5300:3 lu9210:22 lu10620:22 lu10940:22; fi; W=$PSX_MTN_WORK; B=$PSX_MTN_TREE/Assets/PSXRacing; S="$PSX_MTN_SANDBOX/Assets/PSXRacing"; RA=$PSX_MTN_WORK/runA.ps1; cd $W
grep -q MTNROADS "$PSX_MTN_SANDBOX/AGENT_LOCK.txt" || { echo "sbA is not mine"; exit 1; }
cp "$B/Editor/PSXRacingBuilder.cs" "$S/Editor/"; for f in WideRoad WideOver Stage StageSideRoads MtnWalks StageTown; do cp "$B/Editor/PSXRacingBuilder.$f.cs" "$S/Editor/"; done; cp $W/MtnBoxRun_new.cs "$S/Editor/MtnBoxRun.cs"; cp "$B"/Art/Gillespie/Wide*.png "$S/Art/Gillespie/"; cp $J "$S/Art/$A/${P}_wide.json"
L=""; for q in $*; do L="$L ${q%:*}=jn/${q%:*}/done${q#*:}.json"; done; X=$(bash py.sh jn/autocams.py $P cams_$P.txt $L | tr -d '\r' | tail -1); echo "boxes $X"
bash $W/tcA.sh | tee /tmp/tc_$P.txt; grep -q "error" /tmp/tc_$P.txt && exit 2
echo "build $(date +%H:%M:%S)"; powershell -NoProfile -ExecutionPolicy Bypass -File $RA -Method PSXRacing.EditorTools.MtnBoxRun.BuildDump -Log ${P}_build$N.log -Max 30 -Stage $G -Extra "PSX_MTN_ALL=1;PSX_MTN_BOX=$X;PSX_MTN_PRINT=$PSX_MTN_STORE\\dumps\\$P$N.txt" || exit 3
bash $W/sheets.sh; for q in $*; do bash py.sh mtncheck.py jn/${q%:*}/done${q#*:}.json "$PSX_MTN_STORE/dumps/$P$N.txt" wp/$P.npy > jn/${q%:*}/check$N.txt 2>&1; echo "== ${q%:*}"; grep "FAIL\|CHECKS\|Error" jn/${q%:*}/check$N.txt | cut -c1-300; done
bash shots.sh $G cams_$P.txt $P$N; echo "== lay $G done $(date +%H:%M)"
