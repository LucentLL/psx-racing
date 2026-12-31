# uc/al2.py DATA PLAN.json OUTDIR : the surfaces between the cut lines, each solved with its rows forced beside the cuts
import sys,json,os,numpy as np,shapely; A=sys.argv; D,PF,OUT=A[1:4];  os.environ['JRINGS']='uc/ow117/al_isl.json'; os.environ['JMAP']=D+'/Assets/PSXRacing/Resources/charlotte_city.bytes'; ONLY=[int(x) for x in A[4].split(',')] if len(A)>4 else None
sys.path[:0]=['uc','.']; sys.argv=[A[0]]; import solve as S,out as O,ow; from shapely.geometry import Polygon,LineString
os.makedirs(OUT,exist_ok=True); PLN=json.load(open(PF)); s0,s1=PLN[0]['s0'],PLN[-1]['s1']; S.FAR=170.; S.INNER.clear(); GAP=1.
S.ISL=[(Polygon(q['ring']).buffer(0),q) for q in json.load(open('uc/ow117/al_isl.json'))]; S.ISLT=shapely.STRtree([p for p,_ in S.ISL]); O.ISL,O.ISLT=S.ISL,S.ISLT
SS=np.arange(s0-250,s1+250,.5); M,T,N=ow.frame(SS)
def sta(p): d=np.asarray(p,float)-M; t=(d*T).sum(1); y=(d*N).sum(1); i=np.where((t[:-1]>=0)&(t[1:]<0)&(abs(y[:-1])<150))[0]; i=i[np.argmin(abs(y[i]))]; return SS[i],y[i]
_tw=S.twin; S.twin=lambda a,b:_tw(a,b) and a['name']!='Farm Pond Lane'   # (its north leg's halves stand apart, a planted strip between two curbs)
F={}
for j,q in enumerate(PLN):
    al_=set(q['nodes']); hv={0:[],1:[]}
    for m in q['nodes']: hv[int(sta(S.N[m])[1]>8)].append(m)
    g=set()   # the crossings of each half; a half without one: the node nearest the middle
    for h in hv.values(): c3=[m for m in h if len(S.NE[m])>2]; g|=set(c3) if c3 else {min(h,key=lambda m:abs(sta(S.N[m])[0]-(q['s0']+q['s1'])/2))}
    f={}
    for m in g:
        for ei in S.NE[m]:
            e=S.E[ei]; o=e['b'] if e['a']==m else e['a']
            if o in g or not e['name'] or not str(e['name']).startswith('Albemarle'): continue
            w_=S.walk(m,ei); P,d=w_['P'],w_['d']
            if w_['at'] in g: continue
            X=[(x,sta(S.at(P,d,np.array([x]))[0])[0]) for x in np.arange(0,min(d[-1],168),2.)]; up=X[min(5,len(X)-1)][1]>X[0][1]
            c=(q['s1']-GAP-(0 if j<len(PLN)-1 else 0)) if up else (q['s0']+GAP+(1. if j==0 else 0)); f[ei]=float(np.interp(c,[v for _,v in X],[x for x,_ in X]) if up else np.interp(-c,[-v for _,v in X],[x for x,_ in X]))
    F[tuple(sorted(g))]=f
_solve=S.solve; base={25574:14.8}
def solve(n,G=None):
    k=next(k for k in F if n in k); S.FORCE.clear(); S.FORCE.update(base); S.FORCE.update(F[k]); r=_solve(n,G)
    if r['why'] is None and set(r['grp'])!=set(G): r['note'].append('GROWN to %s'%sorted(r['grp']))
    return r
O.solve=solve; todo=[k for i,k in enumerate(F) if ONLY is None or i in ONLY]; K,bad=O.write(OUT,todo)
print(len(K),'surfaces of',len(todo)); [print('REFUSED',*x) for x in bad]
for r in sorted(K,key=lambda r:sta(S.N[min(r['grp'])])[0]):
    p=Polygon(r['g']['ring']); print('nodes',sorted(r['grp']),'area %.0f'%p.area,'points',len(r['g']['ring']),'holes',len(r['g']['holes']),r['note'][:4])
    for q in r['rows']: a,b=sta(q['p']); print('    %s %s row at s %.1f y %.1f, left %.1f right %.1f %s'%(q['piece'],S.E[q['piece']]['name'][:18] if S.E[q['piece']]['name'] else '',a,b,q['dl'],q['dr'],q['in'] or ''))
    print('    open ends',[(round(sta(o[:2])[0]),round(sta(o[:2])[1]),round(o[2],1)) for o in r['opens']])
