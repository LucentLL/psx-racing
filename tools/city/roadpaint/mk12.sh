# mk12.sh OLD NEW : full package NEW = OLD (GROUND's) with LANES' newer car lanes, barred turns, crosswalk records and lane plan pieces; paint plan with the curbs of OLD's outlines and the rings' paint again on top
export MSYS2_ARG_CONV_EXCL='*'; X="D:/Claude Code/scratch_1224/batch1"; O="$X/$1"; N="$X/$2"; L="$X/root10/Assets/PSXRacing/Resources"; R="$N/Assets/PSXRacing/Resources"; T="D:/Claude Code/wt/lanes1224/tools/city/roadpaint"
[ -d "$N" ] || cp -rp "$O" "$N"
for f in "$X"/root10/traces/*.txt "$X/root10/traces/zones.json"; do case "$f" in */curbs6.txt|*/chains6.txt|*/shift6.txt) ;; *) cp "$f" "$N/traces/";; esac; done
py -3 "$T/plan_curbs.py" pp10.bytes "$N/CityPlan/charlotte_islandplan.bytes" "$N/CityPlan/charlotte_outlines.bytes" pp12.bytes | tail -1
py -3 -W ignore "D:/Claude Code/wt/ground/tools/city/ring_paint.py" "$R/charlotte_paintplan.bytes" pp12.bytes C:/Users/mcgee/PSXWork/batch1/from_ground/rings10/all_paint.json | tail -2
cp nt10.bytes "$R/charlotte_noturn.bytes"; cp cw10.bytes "$R/charlotte_crosswalks.bytes"
[ -n "$3" ] && py -3 - "$O/Assets/PSXRacing/Resources/charlotte_laneplan_read.bytes" "$L/charlotte_laneplan_read.bytes" "$R/charlotte_laneplan_read.bytes" $3 <<'P'
import sys; A,B,OUT,*ids=sys.argv[1:]; sys.argv=['x']; sys.path.insert(0,'D:/Claude Code/scratch_1224/lanes'); from street import *
a=Lanes(A); b=Lanes(B); c=City(OUT.replace('laneplan_read','city'))
for i in map(int,ids):
    L=cum(c.P[i])[-1]; k=b.get(i,L); o=a.get(i,L); sd=lambda K,j:[(q[0],q[j]) for q in K if q[j]==q[j]] or None
    h=b.hdr(i); a.r[i]=b.r[i]; a.put(i,L,[(q[0],q[3]) for q in k],sd(o,1),sd(o,2),step=5.); print(i,'S',k[:,3].min(),k[:,3].max(),'sides kept',len(sd(o,1) or []),len(sd(o,2) or []),'rule new',rule_add(a,[i]))
a.write(OUT); print('records other than the old',[i for i in range(len(a.r)) if a.r[i]!=Lanes(A).r[i]] if 0 else '')
P
(cd "$N"; md5sum Assets/PSXRacing/Resources/*.bytes CityPlan/*.bytes | cut -c1-8,33- > ../$2.md5); for f in $(cd "$N"; find Assets CityPlan -type f); do cmp -s "$O/$f" "$N/$f" || echo changed $f; done
