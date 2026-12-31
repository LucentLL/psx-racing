# photofit.py STRIPS_IN MEDIANS_FOLDER SURVEY.pkl OUT.json [FROM.json: ends of the street] : lines read straight off the photo, cut at the medians, crosswalks and stop bars somebody else traced; his stop bars put in; what lies off the pavement is listed
import sys,json,pickle,collections; A=sys.argv[1:]; sys.dont_write_bytecode=True; sys.path[:0]=['.']; import numpy as np,roadline as RL; from shapely import ops,geometry as G,prepared,contains_xy
J=json.load(open(A[0])); B=A[1].rstrip('/')+'/'; X=json.load(open(B+'crossings.json')); med=json.load(open(B+'medians.json')); Z=pickle.load(open(A[2],'rb')); U=Z['Um']
def bar(w,b): return G.LineString([w['p0'],w['p1']]).buffer(w['width']/2+b,cap_style=2)
CW=[bar(w,.25) for w in X['crosswalks']]; SB=[(bar(w,.15),w) for w in X['stop_bars']+X['rail_crossing_bars']]; MD=[G.Polygon(m['ring']).buffer(-.05) for m in med]
block=ops.unary_union(CW+[b for b,_ in SB]+MD); from shapely.strtree import STRtree
UU=U.buffer(.15); S=200.; cells={}
def paved(p):
    o=np.zeros(len(p),bool); k=np.floor(p/S).astype(int)
    for c in np.unique(k,axis=0):
        t=tuple(c)
        if t not in cells: cells[t]=UU.intersection(G.box(c[0]*S,c[1]*S,c[0]*S+S,c[1]*S+S))
        j=(k==c).all(1); o[j]=contains_xy(cells[t],p[j,0],p[j,1])
    return o
O=[]; L=collections.defaultdict(list); between=[]
# the room between a stop bar and the crosswalk behind it: no line there
for b,w in SB[:len(X['stop_bars'])]:
    m=np.mean([w['p0'],w['p1']],0); near=[c for c in CW if c.distance(G.LineString([w['p0'],w['p1']]))<4.5]
    for c in near: between.append(ops.unary_union([b,c]).convex_hull if ops.unary_union([b,c]).convex_hull.area<c.area+b.area+80 else b)
BT=ops.unary_union(between) if between else G.Polygon()
for o in J:
    p=np.array(o['pts'],float)
    if len(p)<2 or o['kind'] in('arrow','word','railroad X'):
        if not paved(p).all(): L['off the pavement'].append((o['road'],o['kind'],o['style'],o.get('from_m'),p[0].tolist()))
        O.append(o); continue
    k=RL.cum(p); s=np.arange(0,k[-1]+.05,.1); q=RL.at(p,k,np.minimum(s,k[-1])); hit=contains_xy(block,q[:,0],q[:,1]); hb=contains_xy(BT,q[:,0],q[:,1]); on=paved(q)
    if o['kind'] in('chevron','diagonal','yellow hatching','gore line'): hb[:]=False
    keep=~hit&~hb; off=~on&keep
    if off.sum()>5: L['off the pavement'].append((o['road'],o['kind'],o['style'],o.get('from_m'),'%.1f m'%(off.sum()*.1),np.round(q[np.flatnonzero(off)[len(np.flatnonzero(off))//2]],0).tolist()))
    e=np.flatnonzero(np.diff(np.r_[0,keep.astype(int),0])); n=0; mn={'broken':3.,'dots':2.}.get(o['style'],1.2 if len(p)>2 else .5)
    for a,b in zip(e[::2],e[1::2]):
        if (b-a)*.1<mn: L['short piece dropped'].append((o['road'],o['kind'],round((b-a)*.1,1))); continue
        m=np.unique(np.r_[np.arange(s[a],s[b-1],1.),s[b-1]]); r=dict(o); r['pts']=np.round(RL.at(p,k,np.minimum(m,k[-1])),2).tolist(); O.append(r); n+=1
    if hit.any() or hb.any(): L['cut'].append((o['road'],o['kind'],round(float((hit|hb).sum()*.1),1),n))
for w in X['stop_bars']+X['rail_crossing_bars']: O.append(dict(road=A[1].rstrip('/').split('/')[-1].title()+' (MEDIANS)',kind='stop bar' if w in X['stop_bars'] else 'railroad bar',style='solid',col='w',width=w['width'],from_m=w['at_m'],to_m=w['at_m'],pts=[w['p0'],w['p1']]))
json.dump(O,open(A[3],'w')); print(len(J),'items in,',len(O),'out;',collections.Counter(o['kind'] for o in O))
for k,v in L.items(): print('==',k,len(v)); [print('  ',*x) for x in v[:45]]
