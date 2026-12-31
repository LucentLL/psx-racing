# uc/witness.py DATA ORDER.tsv OUT.tsv : second witness for every missing side street: does the state's road table (ground/ncdot/clt.pkl, every public street with its center line) have a street of its own leaving the main road at this mouth?
# yes = a state line comes within 16 m of the mouth, on the mouth's side of the main road, and runs on at least 20 m away from every street of our file; name = its name is the survey's name. The survey alone also holds old alleys and pedestrian courts in the right of way (The Plaza at E 36th St).
import sys,csv,pickle,re,collections,numpy as np,shapely; sys.path[:0]=[r'D:\Claude Code\wt\ground\tools\city']; import county_pavement as cp
from shapely.geometry import LineString,Point
D,INP,OUT=sys.argv[1:4]; R,G=pickle.load(open('C:/Users/mcgee/PSXWork/ground/ncdot/clt.pkl','rb')); N,ctl,E,NE=cp.read_map(D+'/Assets/PSXRacing/Resources/charlotte_city.bytes'); LN=[LineString(e['pts']) if len(e['pts'])>1 else Point(e['pts'][0]) for e in E]; T=shapely.STRtree(LN)
SUF={'st','street','rd','road','bv','blvd','boulevard','dr','drive','av','ave','avenue','ln','lane','hy','hwy','highway','py','pkwy','parkway','ct','court','pl','place','wy','way','cr','cir','circle','tl','trl','trail','ext'}; DIR={'n','s','e','w','north','south','east','west'}
def key(s):
    w=[{'mount':'mt','saint':'st'}.get(q,q) for q in re.sub(r'[^a-z0-9 ]',' ',(s or '').lower().replace("'",'')).split()]
    while len(w)>1 and w[0] in DIR: w=w[1:]
    while len(w)>1 and (w[-1] in SUF or w[-1] in DIR): w=w[:-1]
    return ''.join(w)
SL,SO=[],[]
for k,g in enumerate(G):
    if R[k]['RouteClass'] in('80','81','1'): continue
    for p in g:
        p=np.asarray(p,float)[:,:2]
        if len(p)>1 and np.hypot(*(p[1:]-p[:-1]).T).sum()>1: SL.append(LineString(p)); SO.append(k)
def sgn(l,q):
    s=l.project(q); a,b=(np.array(l.interpolate(v).coords[0]) for v in(max(s-4,0),min(s+4,l.length))); c=np.array(q.coords[0])-a; return (b-a)[0]*c[1]-(b-a)[1]*c[0]>0
ST=shapely.STRtree(SL); O=[]; C=collections.Counter()
for r in csv.DictReader(open(INP,encoding='utf-8'),delimiter='\t'):
    p=Point(float(r['x']),float(r['z'])); own=key(r['name_in_survey']); best=None; M=LN[int(r['piece'])]; side=lambda q:sgn(M,q); me=side(p); loc=shapely.unary_union([LN[i] for i in T.query(p.buffer(160))])
    by=collections.defaultdict(list); [by[(R[SO[i]]['RouteID'],R[SO[i]]['StreetName'])].append(i) for i in ST.query(p.buffer(20),predicate='intersects')]
    for (rid,nm),I in by.items():
        l=shapely.unary_union([SL[i] for i in ST.query(p.buffer(150)) if R[SO[i]]['RouteID']==rid]); f=l.intersection(p.buffer(100)).difference(loc.buffer(12)); f=[q for q in getattr(f,'geoms',[f]) if q.length>3 and q.distance(p)<25 and l.distance(p)<14 and any(side(Point(c))==me for c in shapely.get_coordinates(shapely.segmentize(q,3.)) if p.distance(Point(c))<32)]; L=sum(q.length for q in f)
        if L<20: continue
        c=(key(nm)==own and own!='',max(loc.distance(Point(x)) for q in f for x in shapely.get_coordinates(q))>=25,-round(l.distance(p)/3),L)
        if best is None or c>best[0]: best=(c,nm,l.distance(p),R[SO[I[0]]])
    v='no' if best is None else 'name' if best[0][0] else 'other name'; C[r['group'],v]+=1; O.append((r['order'],r['group'],r['name_in_survey'],r['width_m'],v,best[1] if best else '','%.0f'%best[0][3] if best else '','%.1f'%best[2] if best else '',best[3]['ThruLaneCount'] if best else '',best[3]['SrfcWidth'] if best else ''))
open(OUT,'w',encoding='utf-8').write('order\tgroup\tname_in_survey\twidth_m\tstate\tname_in_state\tm_of_it_within_100\tm_to_mouth\tstate_lanes\tstate_width_ft\n'+''.join('\t'.join(map(str,o))+'\n' for o in O))
for g in'123': print('group',g,{v:n for (a,v),n in C.items() if a==g})
print('group 1 without:',[(o[0],o[2],o[3]) for o in O if o[1]=='1' and o[4]=='no']); print('group 1 other name:',[(o[0],o[2],o[5]) for o in O if o[1]=='1' and o[4]=='other name'])
