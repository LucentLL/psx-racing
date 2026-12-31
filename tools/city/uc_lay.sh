# uc/lay.sh BASE_NO NEW_NO ORDERS : data folder NEW = BASE + the missing side streets of these places (laystreets.py) + a round turnaround at every end that joins nothing; log uc/layNEW.log, list uc/layNEW.json, refused uc/layNEW_refused.txt
# a place that is refused half way has already cut the main road, so the run is made again without the refused ones
cd /c/Users/mcgee/PSXWork/ground/j145; . ./lowme.sh; B="D:/Claude Code/scratch_1224/ground/t145"; [ -e "$B/data$2" ] && { echo "data$2 is there already"; exit 1; }; O=$3; : > uc/lay$2_refused.txt
for t in 1 2 3; do py -3 -W ignore uc/laystreets.py "$B/data$1" "$B/data$2" $O uc/lay$2.json > uc/lay$2.log 2>&1 || { tail -4 uc/lay$2.log; exit 1; }; grep '"bad"' uc/lay$2.log | cut -c1-260 >> uc/lay$2_refused.txt; [ $(grep -c '"bad"' uc/lay$2.log) = 0 ] && break; O=$(py -3 -c "import json,sys; print(','.join(v['order'] for v in json.load(open('uc/lay$2.json')) if 'bad' not in v))"); done
L=$(grep '^LAST ' uc/lay$2.log | cut -d' ' -f2-); cp -r "$B/data$1" "$B/data$2"; cp -r "$L/." "$B/data$2/"
py -3 -W ignore uc/turnends.py "$B/data$2" $(py -3 -W ignore uc/layends.py "$B/data$2" uc/lay$2.json); cat uc/lay$2_refused.txt | cut -c1-160
