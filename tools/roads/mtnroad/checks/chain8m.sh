# chain8m.sh : Main Street 8 built, checked, photographed
cd $PSX_MTN_WORK; [ -f STOPQUEUE ] && exit 1
MJ=main/mesh/joined25.json bash town.sh 8 > town8.log 2>&1; r=$?; echo "town.sh ended $r"; [ $r -eq 0 ] || exit $r
bash shots.sh BlowingRock cams_main.txt main8 > shots_main8.txt 2>&1; tail -1 shots_main8.txt; echo "== MAIN 8 PICTURES $(date +%H:%M:%S)"
