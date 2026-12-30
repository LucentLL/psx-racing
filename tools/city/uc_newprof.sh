# uc/newprof.sh OLDN NEWN OLDP NEWP OLDE NEWE OLDR NEWR OLDJ NEWJ : LANES sent a new lane plan and profile (street file unchanged): new data folder, edge field, crossings solved again, outline set, keepground. e.g. 76 79 13 14 14 15 14 16 31 32
cd /c/Users/mcgee/PSXWork/ground/j145; . ./lowme.sh; T="/d/Claude Code/scratch_1224/ground/t145"; L=${LF:-/c/Users/mcgee/PSXWork/batch1/from_lanes/uc_profile41b}; R=Assets/PSXRacing/Resources
(cd $L; md5sum -c md5.txt 2>&1 | grep -v ": OK"); [ -e "$T/data$2" ] || cp -r "$T/data$1" "$T/data$2"; cp $L/charlotte_laneplan_read.bytes "$T/data$2/$R/"; for f in charlotte_city charlotte_paintplan; do cmp -s $L/$f.bytes "$T/data$2/$R/$f.bytes" && echo "same $f" || echo "own $f stays"; done
cp $L/profile_c7.tsv uc/profile$4.tsv; cp $L/medians_c7.json uc/medians_$4.json; sed "s/E$5.npz/E$6.npz/;s/data$1/data$2/;s/profile$3.tsv/profile$4.tsv/" uc/env$3.sh > uc/env$4.sh; . uc/env$4.sh; echo $PROF $JEDGE $JM
py -3 -W ignore uc/profdiff.py uc/profile$3.tsv uc/profile$4.tsv 2>&1 | head -14 | cut -c1-200; py -3 -W ignore uc/edgeline.py uc/profile$4.tsv C:/Users/mcgee/PSXWork/batch1/from_ground/curbs_c7.tsv uc/E$6.npz 2>&1 | tail -3 | cut -c1-200
mkdir -p uc/r$8; py -3 -W ignore uc/resolve.py uc/j24 uc/r$8/t uc/lap_c7.npy 4 > uc/r$8.log 2>&1; diff <(cut -c1-200 uc/r$7.log) <(cut -c1-200 uc/r$8.log) | head -20
J="2342 3336 3339 11022 3471 2266 2638 4434 251 11025 250 11027"; P=""; for j in $J; do P="$P uc/r$8/t_$j"; done; rm -rf uc/j${10}; bash uc/makeset8.sh uc/j${10} uc/j24 25596 20584 "$(echo $J 5550 3473 | tr ' ' ',')" "$P uc/q8c12 uc/q8k12 uc/c9o" 2>&1 | cut -c1-420
for t in smoothedge.py hooks.py uc/mouthbad.py; do echo "== $t"; py -3 -W ignore $t uc/j${10}/outlines145.json 2>&1 | tail -3 | cut -c1-200; done
py -3 -W ignore - ${9} ${10} <<'P'
import json,sys,numpy as np; from shapely.geometry import Polygon
A,B=({j['junction']:j for j in json.load(open('uc/j%s/outlines145.json'%d))} for d in sys.argv[1:3]); print(len(A),len(B),set(A)^set(B)); o=[]
for k in B:
    p,q=(Polygon(x[k]['outline']).buffer(0) for x in(A,B)); d=p.symmetric_difference(q)
    if d.area>.5: c=[(round(g.area,1),round(2*g.area/max(g.length,.1),2),round(g.centroid.x),round(g.centroid.y)) for g in getattr(d,'geoms',[d]) if g.area>1]; c.sort(reverse=True); o.append((round(d.area),k,c[:7]))
for x in sorted(o,reverse=True): print(*x)
P
diff uc/j$9/rows145.tsv uc/j${10}/rows145.tsv | wc -l; cp uc/j${10}/charlotte_outlines.bytes "$T/data$2/CityPlan/"; date +%H:%M
