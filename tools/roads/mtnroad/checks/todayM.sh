# todayM.sh : Blowing Rock as PC148 has it (its own land file, 7,756 to 9,436 m laid), the same cameras as Main Street's new pictures, for the sheets "today beside new"
cd $PSX_MTN_WORK; S="$PSX_MTN_SANDBOX/Assets/PSXRacing"
until grep -q "shots done" shots_main7.txt 2>/dev/null; do head -c 11 $PSX_LAB/EXE_LOCK.txt | grep -q OWNER && exit 1; [ -f STOPQUEUE ] && exit 1; sleep 10; done
[ -f STOPQUEUE ] && exit 1; cp acc/brock_148.json "$S/Art/BlowingRock/brock_wide.json"; echo "today's build $(date +%H:%M:%S)"
powershell -NoProfile -ExecutionPolicy Bypass -File $PSX_MTN_WORK/runA.ps1 -Method PSXRacing.EditorTools.MtnBoxRun.BuildDump -Log town_today.log -Max 25 -Stage BlowingRock -Extra "PSX_MTN_ALL=1;PSX_MTN_BOX=-684,-1358,1704,616|-2130,-40,-1790,340|-1010,-880,-680,-560;PSX_MTN_PRINT=$PSX_MTN_OUT\\dumps\\town_today.txt" || exit 3
bash sheets.sh; bash shots.sh BlowingRock cams_today.txt main_today; echo "== TODAY PICTURES $(date +%H:%M:%S)"
