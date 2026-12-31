# uc/alcheck.sh TILES DATA LIST OWN.json DRIVES.json s0 s1 : every check learned on Albemarle, after each bake of a traced stretch; one line per find, 0 finds = silent
cd /c/Users/mcgee/PSXWork/ground/j145; . ./lowbn.sh >/dev/null; export PYTHONIOENCODING=utf-8 OWEND=4300; T="D:/Claude Code/scratch_1224/ground/t145"; N=$(basename $1)
echo "== 1 surfaces not laid"; py -3 uc/refused.py "$T/$N/$N.log" $4 | tail -2 | cut -c1-300
echo "== 2 surface against its outline (holes, pavement missing)"; py -3 -W ignore uc/ringcheck.py "$T/$2" "$T/$N" $4 2>&1 | tail -6 | cut -c1-260
echo "== 3 driveways: grass, hole or step on the way in"; py -3 -W ignore uc/mouthgap.py "$T/$N" $5 2>&1 | tail -14 | cut -c1-200
echo "== 4 walks off their place or missing"; py -3 -W ignore uc/walkat.py "$T/$2" "$T/$N" $6 $7 6 2>&1 | tail -24 | cut -c1-200
echo "== 5 old paint under the new"; while IFS=, read a b; do [ -f "$T/$N/t${a}_$b.bin" ] && py -3 -W ignore uc/oldpaint.py "$T/$N/t${a}_$b.bin" 2>&1 | tail -2 | cut -c1-200; done < t/$3
echo "== 6 drawn and never seen"; py -3 -W ignore uc/hidden.py "$T/$N" $(tr -d '\r' < t/$3 | tr '\n' ' ') 2>&1 | tail -1 | cut -c1-400
echo "== 7 islands over each other"; py -3 -W ignore uc/islover.py "$T/$2" $3 | tail -4 | cut -c1-200
