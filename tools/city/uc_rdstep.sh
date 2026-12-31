# uc/rdstep.sh ROAD DATA BASE S0 S1 : after rdpre.sh: outlines, walks, lots, islands, paint, crosswalks, parking rows of a traced road into DATA (BASE = the data folder the plans are read from, with every road traced before; only read)
cd /c/Users/mcgee/PSXWork/ground/j145; . ./lowbn.sh; export PYTHONIOENCODING=utf-8 OWROAD=$1; T="D:/Claude Code/scratch_1224/ground/t145"; D="$T/$2"; B="$T/$3"; L="$T/laytmp_w$2"; S0=$4; S1=$5; R=Assets/PSXRacing/Resources
read W BOX <<< $(py -3 -c "import sys;sys.path[:0]=['uc','.'];import ow,numpy as np;P=ow.xy([(s,y) for s in np.arange($S0,$S1,20) for y in(-90,100)]);print(ow.WD,'%d,%d,%d,%d'%(*P.min(0),*P.max(0)))" | tr -d '\r'); echo $W $BOX
cp "$B/CityPlan/charlotte_outlines.bytes" "$D/CityPlan/charlotte_outlines.bytes"; py -3 -W ignore uc/al3.py "$D" ${W}al2p $S0 $S1 > ${W}al3.log 2>&1 || { tail -4 ${W}al3.log; exit 1; }; tail -2 ${W}al3.log
[ -f ${W}al_new.json ] || echo '[]' > ${W}al_new.json
PCS=$(py -3 - "$D" <<'P'
import sys; sys.path[:0]=['uc','.']; import ow,olblock as O,streetfile as F,json
D=sys.argv[1]; k=F.Kit(D); own=set(json.load(open(ow.WD+'al_own.json'))); p=set()
for b in O.read(D+'/CityPlan/charlotte_outlines.bytes')[1]:
    if b['own'] in own: p|={a[0] for a in b['arms']}|set(b['inside'])
al=sorted({e for e in p if str(k.names[k.E[e][2]]).startswith(ow.MAIN) and k.E[e][3]==ow.CLS}|set(json.load(open(ow.WD+'al_new.json')))); json.dump([al,sorted(p)],open(ow.WD+'al_pieces.json','w')); print(','.join(map(str,al)))
P
); PCS=$(echo $PCS | tr -d '\r'); echo pieces $PCS; mkdir -p "$L"; for f in walkstrip walkplan; do cp "$B/$R/charlotte_$f.bytes" "$D/$R/"; done; cp "$B/CityPlan/charlotte_lotplan.bytes" "$D/CityPlan/"
py -3 -W ignore uc/owwalk.py "$D" "$L" $PCS curb ${W}legs.json > ${W}al_walk.log 2>&1; tail -1 ${W}al_walk.log | cut -c1-200; for f in walkstrip walkplan; do cp "$L/$R/charlotte_$f.bytes" "$D/$R/"; done
OWN=$(py -3 -c "import json;print(','.join(map(str,json.load(open('${W}al_own.json')))))" | tr -d '\r'); [ -f ${W}al_traced_lots.json ] || echo '[]' > ${W}al_traced_lots.json
OWRANGE=$S0,$S1 py -3 -W ignore uc/allots.py "$D" "$B/CityPlan/charlotte_lotplan.bytes" ${W}al_lotplan.bytes $OWN $BOX ${W}al_drives.json ${W}al_traced_lots.json > ${W}al_lots.log 2>&1; tail -1 ${W}al_lots.log | cut -c1-300; cp ${W}al_lotplan.bytes "$D/CityPlan/charlotte_lotplan.bytes"
py -3 -W ignore uc/alisl.py "$B/CityPlan/charlotte_islandplan.bytes" ${W}al_islandplan.bytes $S0 $S1 over > ${W}al_isl.log 2>&1 || { tail -4 ${W}al_isl.log; exit 1; }; grep "runs over\|stays past\|survey median" ${W}al_isl.log | cut -c1-160
cp ${W}al_islandplan.bytes "$D/CityPlan/charlotte_islandplan.bytes"
py -3 -W ignore uc/alplan.py "$D" "$B/$R/charlotte_paintplan.bytes" ${W}al_paintplan.bytes $S0 $S1 2>&1 | cut -c1-300; cp ${W}al_paintplan.bytes "$D/$R/charlotte_paintplan.bytes"
py -3 - "$D/$R/charlotte_walkstrip.bytes" ${W}al_cw.json <<'P'
import struct,json,sys
f=sys.argv[1]; b=open(f,'rb').read(); v,ne=struct.unpack_from('<ii',b,4); p=12
for e in range(ne): n,=struct.unpack_from('<H',b,p); p+=6+4*n+1
n,=struct.unpack_from('<i',b,p); assert p+4+20*n==len(b); R=[struct.unpack_from('<5f',b,p+4+20*i) for i in range(n)]; C=json.load(open(sys.argv[2])); near=lambda r:any(abs((r[0]+r[2])/2-(a[0]+c[0])/2)<30 and abs((r[1]+r[3])/2-(a[1]+c[1])/2)<30 for a,c,w in C)
k=[r for r in R if not near(r)]; print(ne,'pieces',n,'crosswalks, replaced',n-len(k),'new',len(C)); k+=[(*a,*c,w) for a,c,w in C]; open(f,'wb').write(b[:p]+struct.pack('<i',len(k))+b''.join(struct.pack('<5f',*r) for r in k))
P
J=$(py -3 -c "import sys,os;sys.path[:0]=['uc','.'];import ow;f=ow.MB+'parking_rows.json';print(f if os.path.exists(f) else '')" | tr -d '\r'); STALBASE="$B/CityPlan/charlotte_stallplan.bytes" py -3 -W ignore uc/stallplan.py "$D/CityPlan/charlotte_stallplan.bytes" $S0 $S1 $J
date +%H:%M; echo STEP READY
