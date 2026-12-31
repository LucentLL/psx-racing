# uc/alstep.sh DATA BASE NEWDIR : after al0/al1/al2 : outlines, walks, lots, islands, paint, crosswalks of the two miles into DATA (BASE = data the plans are read from)
cd /c/Users/mcgee/PSXWork/ground/j145; . ./lowbn.sh; export PYTHONIOENCODING=utf-8; T="D:/Claude Code/scratch_1224/ground/t145"; D="$T/$1"; B="$T/$2"; W="$T/laytmp_w$1"
cp uc/ow117/outl119_before.bytes "$D/CityPlan/charlotte_outlines.bytes"; py -3 -W ignore uc/al3.py "$D" $3 800 4004 > uc/ow117/al3_$1.log 2>&1 || { tail -4 uc/ow117/al3_$1.log; exit 1; }; tail -2 uc/ow117/al3_$1.log
PCS=$(py -3 - "$D" <<'P'
import sys; sys.path[:0]=['uc','.']; import olblock as O,streetfile as F,json
D=sys.argv[1]; k=F.Kit(D); own=set(json.load(open('uc/ow117/al_own.json'))); p=set()
for b in O.read(D+'/CityPlan/charlotte_outlines.bytes')[1]:
    if b['own'] in own: p|={a[0] for a in b['arms']}|set(b['inside'])
al=sorted({e for e in p if str(k.names[k.E[e][2]]).startswith('Albemarle') and k.E[e][3]==4}|set(json.load(open('uc/ow117/al_new.json')))); json.dump([al,sorted(p)],open('uc/ow117/al_pieces.json','w')); print(','.join(map(str,al)))
P
); echo pieces $PCS; mkdir -p "$W"; cp "$T/laytmp120/CityPlan/charlotte_lotplan.bytes" "$D/CityPlan/"; py -3 -W ignore uc/owwalk.py "$D" "$W" $PCS curb uc/ow117/legs.json > uc/ow117/al_walk_$1.log 2>&1; tail -1 uc/ow117/al_walk_$1.log | cut -c1-200; for f in walkstrip walkplan; do cp "$W/Assets/PSXRacing/Resources/charlotte_$f.bytes" "$D/Assets/PSXRacing/Resources/"; done
OWN=$(py -3 -c "import json;print(','.join(map(str,json.load(open('uc/ow117/al_own.json')))))"); py -3 -W ignore uc/allots.py "$D" "$T/laytmp120/CityPlan/charlotte_lotplan.bytes" uc/ow117/al_lotplan.bytes $OWN 6912,1893,10017,2712 uc/ow117/al_drives.json uc/ow117/al_traced_lots.json > uc/ow117/al_lots.log 2>&1; tail -1 uc/ow117/al_lots.log | cut -c1-300; cp uc/ow117/al_lotplan.bytes "$D/CityPlan/charlotte_lotplan.bytes"
py -3 -W ignore uc/alisl.py "$B/CityPlan/charlotte_islandplan.bytes" uc/ow117/al_islandplan.bytes 800.6 4004 over > uc/ow117/al_isl.log 2>&1 || { tail -4 uc/ow117/al_isl.log; exit 1; }; grep "runs over\|stays past" uc/ow117/al_isl.log | cut -c1-160
cp uc/ow117/al_islandplan.bytes "$D/CityPlan/charlotte_islandplan.bytes"
py -3 -W ignore uc/alplan.py "$D" "$B/Assets/PSXRacing/Resources/charlotte_paintplan.bytes" uc/ow117/al_paintplan.bytes 800.6 4004 2>&1 | cut -c1-300; cp uc/ow117/al_paintplan.bytes "$D/Assets/PSXRacing/Resources/charlotte_paintplan.bytes"
py -3 - "$D/Assets/PSXRacing/Resources/charlotte_walkstrip.bytes" <<'P'
import struct,json,sys
f=sys.argv[1]; b=open(f,'rb').read(); v,ne=struct.unpack_from('<ii',b,4); p=12
for e in range(ne): n,=struct.unpack_from('<H',b,p); p+=6+4*n+1
n,=struct.unpack_from('<i',b,p); assert p+4+20*n==len(b); R=[struct.unpack_from('<5f',b,p+4+20*i) for i in range(n)]; C=json.load(open('uc/ow117/al_cw.json')); near=lambda r:any(abs((r[0]+r[2])/2-(a[0]+c[0])/2)<30 and abs((r[1]+r[3])/2-(a[1]+c[1])/2)<30 for a,c,w in C)
k=[r for r in R if not near(r)]; print(ne,'pieces',n,'crosswalks, replaced',n-len(k),'new',len(C)); k+=[(*a,*c,w) for a,c,w in C]; open(f,'wb').write(b[:p]+struct.pack('<i',len(k))+b''.join(struct.pack('<5f',*r) for r in k))
P
py -3 -W ignore uc/stallplan.py "$D/CityPlan/charlotte_stallplan.bytes" 800.6 4004 C:/Users/mcgee/PSXWork/batch1/from_medians/albemarle/parking_rows.json   # (zones along the legs as long as they are now)
date +%H:%M; echo STEP READY
