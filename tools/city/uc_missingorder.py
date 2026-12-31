# uc/missingorder.py DATA MISSING.tsv OUT.tsv : the order in which the missing side streets are laid (coordinator, 12-30 22:50)
# group 1 = joins a main road (class 2 and up) and has a traffic signal or a marked crosswalk in reality; group 2 = other main roads; group 3 = the rest
# Sources, both on disk, nothing is fetched: tools/city/cache/nodes_all.json (signals, OpenStreetMap 2026-09-12) and cache/layers/crossings.json (crosswalks, same day). A crosswalk counts only
# when the map says it is marked or at a signal; "unmarked" does not count, "no word" is written down as unknown and does not count.
# A signal or crosswalk belongs to a mouth when it lies within ALONG m of it measured along the main road and within ACROSS m measured across it: a signal at the next crossing does not count.
import sys,csv,json,math,collections,numpy as np; sys.path.insert(0,r'D:\Claude Code\wt\ground\tools\city'); import county_pavement as cp
from scipy.spatial import cKDTree; from shapely.geometry import LineString,Point
D,INP,OUT=sys.argv[1:4]; ALONG,ACROSS=20.,40.; C=r'C:\Users\mcgee\PSX Racing\tools\city\cache'
MX=111320.*math.cos(math.radians(cp.LAT0)); xy=lambda n:((n['lon']-cp.LON0)*MX,(n['lat']-cp.LAT0)*111132.)
sig=[]; cw=[]; unk=[]
for n in json.load(open(C+r'\nodes_all.json',encoding='utf-8'))['elements']:
    t=n.get('tags',{})
    if t.get('highway')=='traffic_signals' and t.get('traffic_signals') not in('emergency','blinker','ramp_meter'): sig.append(xy(n))
for n in json.load(open(C+r'\layers\crossings.json',encoding='utf-8'))['elements']:
    if n.get('type')!='node': continue
    t=n.get('tags',{}); c=t.get('crossing',''); m=t.get('crossing:markings','')
    if c=='traffic_signals' or t.get('crossing:signals')=='yes': sig.append(xy(n)); cw.append(xy(n))
    elif c in('unmarked','no') or m=='no': continue
    elif c in('marked','zebra','uncontrolled') or m: cw.append(xy(n))
    else: unk.append(xy(n))
print(len(sig),'signal points,',len(cw),'marked crosswalks,',len(unk),'crosswalks without a word on markings')
N,ctl,E,NE=cp.read_map(D+'/Assets/PSXRacing/Resources/charlotte_city.bytes'); R=list(csv.DictReader(open(INP,encoding='utf-8'),delimiter='\t')); T={k:(np.array(v),cKDTree(v)) for k,v in(('signal',sig),('crosswalk',cw),('unknown',unk)) if v}
for r in R:
    p=np.array([float(r['x']),float(r['z'])]); l=LineString(E[int(r['piece'])]['pts']); s=l.project(Point(p)); a,b=(np.array(l.interpolate(q).coords[0]) for q in(max(s-5,0),min(s+5,l.length))); u=(b-a)/(np.hypot(*(b-a))+1e-9)
    al=ALONG+max(0.,(float(r['mouth_m'])-12)/2)
    for k,(P,t) in T.items():
        q=P[t.query_ball_point(p,math.hypot(al,ACROSS))]-p; ok=(abs(q@u)<=al)&(abs(q@np.array([-u[1],u[0]]))<=ACROSS) if len(q) else np.zeros(0,bool); r[k]='%.0f'%np.hypot(*q[ok].T).min() if ok.any() else ''
    c=int(r['class']); r['group']=3 if c<2 else 1 if r['signal'] or r['crosswalk'] else 2
rank=lambda r:(r['group'],0 if r['on_a_race_route']=='1' else 1,0 if r['signal'] else 1,-int(r['class']),-float(r['reach_m']))
R.sort(key=rank); H=['order','group','signal','crosswalk','unknown']+[h for h in R[0] if h not in('group','signal','crosswalk','unknown')]
for i,r in enumerate(R): r['order']=i+1
open(OUT,'w',encoding='utf-8').write('\t'.join({'signal':'signal_m','crosswalk':'crosswalk_m','unknown':'crosswalk_unknown_m'}.get(h,h) for h in H)+'\n'+''.join('\t'.join(str(r[h]) for h in H)+'\n' for r in R))
g=collections.Counter(r['group'] for r in R); print('groups',dict(g),'| group 1: signal',sum(r['group']==1 and r['signal']!='' for r in R),', crosswalk only',sum(r['group']==1 and r['signal']=='' for r in R),'| group 2 with a crosswalk of unknown marking',sum(r['group']==2 and r['unknown']!='' for r in R))
for k in(5,4,3,2): print('class',k,collections.Counter(r['group'] for r in R if int(r['class'])==k))
print('Albemarle Road',collections.Counter(r['group'] for r in R if 'albemarle' in r['street'].lower()))
rng=np.random.default_rng(60123060)
for q in(1,2): l=[r for r in R if r['group']==q]; print('by lot, group',q,[(r['order'],r['x'],r['z'],r['street'],r['name_in_survey']) for r in(l[i] for i in sorted(rng.choice(len(l),min(12,len(l)),replace=False)))])
